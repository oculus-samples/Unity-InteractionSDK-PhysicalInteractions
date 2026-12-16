/*
 * Copyright (c) Meta Platforms, Inc. and affiliates.
 * All rights reserved.
 *
 * Licensed under the Oculus SDK License Agreement (the "License");
 * you may not use the Oculus SDK except in compliance with the License,
 * which is provided at the time of installation or download, or which
 * otherwise accompanies this software in either electronic or hard copy form.
 *
 * You may obtain a copy of the License at
 *
 * https://developer.oculus.com/licenses/oculussdk/
 *
 * Unless required by applicable law or agreed to in writing, the Oculus SDK
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */

using System;
using System.Collections.Generic;
using Meta.XR.Interaction.Input;
using Oculus.Interaction;
using Oculus.Interaction.Input;
using UnityEngine;
using HandJoint = Meta.XR.Interaction.Input.HandJoint;
using IHand = Meta.XR.Interaction.Input.IHand;

namespace Meta.XR.Interaction.Grab.Editor
{
    /// <summary>
    /// Caller-driven collision fitting of an independent input hand. Each movable joint curls
    /// from identity to 90 degrees or first downstream contact before advancing to its child.
    /// Thumb1 and Pinky0 retain their source parent-relative rotations. A finger overlapping
    /// a target in its initial open pose stays open and locked while the other fingers fit.
    /// Call TryUpdate and Dispose on the Unity main thread; treat published data as read-only.
    /// </summary>
    /// <remarks>
    /// Capsules approximate thickness, not skinned-mesh contact or self-collision. Nonuniform
    /// authored placement uses conservative round capsule radii. Spatially bounded steps reduce
    /// tunnelling but are not continuous collision detection. Unity's ComputePenetration ignores
    /// backfaces, so contact with non-convex meshes, particularly enclosing geometry, is limited.
    /// Supplied hands must be valid. No input subscription or update schedule is installed.
    /// </remarks>
    internal sealed class HandGrabPoseCollisionHand : IHand, IDisposable
    {
        public sealed class Settings
        {
            public int RefinementIterations { get; } = 12;
            public float AngularStepDegrees { get; } = 2f;
            public float SpatialTolerance { get; } = 0.001f;
            public float ContactTolerance { get; } = 0.0001f;
            public float FallbackFingerRadius { get; } = 0.006f;
        }

        private readonly IHand _source;
        private readonly Transform _authoredPlacement;
        private readonly HandData _working = new HandData();
        private readonly JointFreedom[] _workingFreedoms = new JointFreedom[Constants.NUM_FINGERS];
        private readonly List<Collider> _targets = new List<Collider>();
        private CapsuleCollider _probe;
        private Matrix4x4 _placement;
        private float _maximumScale;
        private Vector3 _curlAxis;

        public Settings Configuration { get; } = new Settings();
        public HandData HandData { get; } = new HandData();
        public Transform TrackingSpace { get; private set; }
        public Transform CollisionRoot { get; set; }
        public HandGrabPoseResult.FingerFreedomCollection FingersFreedom { get; private set; }
        public event Action WhenHandUpdated;

        /// <param name="source">Independent hand supplying parent-local geometry and fixed rotations.</param>
        /// <param name="collisionRoot">Only colliders under this root participate; null means no targets.</param>
        /// <param name="authoredPlacement">Optional final wrist and shape placement. Without it,
        /// the input wrist is used and bone offsets remain physical-sized, independent of tracking scale.</param>
        public HandGrabPoseCollisionHand(IHand source, Transform collisionRoot,
            Transform authoredPlacement = null)
        {
            _source = source;
            CollisionRoot = collisionRoot;
            _authoredPlacement = authoredPlacement;
        }

        /// <summary>
        /// Recomputes from the input, never from the previous fit. Publishes parent-relative data
        /// in the input's tracking frame and converted metadata through stable owned storage.
        /// Initial overlap freezes only that finger at its open pose; the update still publishes.
        /// </summary>
        public bool TryUpdate()
        {
            DiscoverTargets();
            _working.CopyFrom(_source.HandData);
            _working.SetJointSpace(JointSpace.ParentSpace);
            Transform trackingSpace = _source.TrackingSpace;
            HandJoint wrist = _working.GetJoint(HandJointId.HandWristRoot);
            Pose worldWrist = _authoredPlacement != null ? _authoredPlacement.GetPose()
                : trackingSpace != null ? trackingSpace.TransformPose(wrist.Pose.Value) : wrist.Pose.Value;
            _placement = _authoredPlacement != null ? _authoredPlacement.localToWorldMatrix
                : Matrix4x4.TRS(worldWrist.position, worldWrist.rotation, Vector3.one);
            _maximumScale = Mathf.Max(((Vector3)_placement.GetColumn(0)).magnitude,
                Mathf.Max(((Vector3)_placement.GetColumn(1)).magnitude, ((Vector3)_placement.GetColumn(2)).magnitude));
            _curlAxis = _working.Handedness == Handedness.Left ? Constants.LeftThumbSide : -Constants.RightThumbSide;

            // Solve in wrist-local coordinates; the placement matrix applies authored shape scale once.
            HandJoint localWrist = wrist;
            localWrist.SetPose(Pose.identity);
            _working.SetJoint(HandJointId.HandWristRoot, localWrist);
            foreach (HandJointId[] chain in HandJointUtils.FingerToJointList)
            {
                foreach (HandJointId id in chain)
                {
                    if (!IsFixedJoint(id))
                    {
                        SetCurl(id, 0f);
                    }
                }
            }
            if (_targets.Count > 0)
            {
                EnsureProbe();
            }

            Array.Clear(_workingFreedoms, 0, _workingFreedoms.Length);
            for (int finger = 0; finger < Constants.NUM_FINGERS; finger++)
            {
                HandJointId[] chain = HandJointUtils.FingerToJointList[finger];
                if (CheckSegment(HandJointUtils.JointParentList[(int)chain[0]], chain[0])
                    || CheckAffectedSegments(chain, 0))
                {
                    _workingFreedoms[finger] = JointFreedom.Locked;
                    continue;
                }
                for (int j = 0; j < chain.Length - 1; j++)
                {
                    HandJointId id = chain[j];
                    int index = FingersMetadata.HandJointIdToIndex(id);
                    if (!FingersMetadata.HAND_JOINT_CAN_MOVE[index] || IsFixedJoint(id))
                    {
                        continue;
                    }
                    float angle = 0f;
                    while (angle < 90f)
                    {
                        float trial = Mathf.Min(90f, angle + CalculateStep(chain, j));
                        if (!Advance(chain, j, angle, trial))
                        {
                            _workingFreedoms[finger] = JointFreedom.Constrained;
                            break;
                        }
                        angle = trial;
                    }
                }
            }

            wrist.SetPose(trackingSpace != null ? trackingSpace.InverseTransformPose(worldWrist) : worldWrist);
            _working.SetJoint(HandJointId.HandWristRoot, wrist);
            HandData.CopyFrom(_working);
            TrackingSpace = trackingSpace;
            FingersFreedom = new HandGrabPoseResult.FingerFreedomCollection(_workingFreedoms);
            WhenHandUpdated?.Invoke();
            return true;
        }

        private void DiscoverTargets()
        {
            _targets.Clear();
            if (CollisionRoot == null)
            {
                return;
            }
            CollisionRoot.GetComponentsInChildren(false, _targets);
        }

        private bool Advance(HandJointId[] chain, int jointIndex, float safe, float blocked)
        {
            HandJointId id = chain[jointIndex];
            SetCurl(id, blocked);
            if (!CheckAffectedSegments(chain, jointIndex))
            {
                return true;
            }
            for (int iteration = 0; iteration < Configuration.RefinementIterations; iteration++)
            {
                float middle = (safe + blocked) * 0.5f;
                SetCurl(id, middle);
                if (CheckAffectedSegments(chain, jointIndex))
                {
                    blocked = middle;
                }
                else
                {
                    safe = middle;
                }
            }
            SetCurl(id, safe);
            return false;
        }

        private float CalculateStep(HandJointId[] chain, int jointIndex)
        {
            if (_targets.Count == 0)
            {
                return 90f;
            }
            float lever = 0f;
            float minimumRadius = float.MaxValue;
            for (int i = jointIndex + 1; i < chain.Length; i++)
            {
                lever += _working.GetJoint(chain[i]).Pose.Value.position.magnitude * _maximumScale;
                minimumRadius = Mathf.Min(minimumRadius, Radius(chain[i - 1], chain[i]));
            }
            float distance = Mathf.Min(Configuration.SpatialTolerance, minimumRadius * 0.5f);
            return Mathf.Min(Configuration.AngularStepDegrees, distance / Mathf.Max(lever, 1e-6f) * Mathf.Rad2Deg);
        }

        private static bool IsFixedJoint(HandJointId id) =>
            id == HandJointId.HandThumb1 || id == HandJointId.HandPinky0;

        private void SetCurl(HandJointId id, float angle)
        {
            HandJoint joint = _working.GetJoint(id);
            joint.SetPose(new Pose(joint.Pose.Value.position, Quaternion.AngleAxis(angle, _curlAxis)));
            _working.SetJoint(id, joint);
        }

        private bool CheckAffectedSegments(HandJointId[] chain, int start)
        {
            for (int i = start; i < chain.Length - 1; i++)
            {
                if (CheckSegment(chain[i], chain[i + 1]))
                {
                    return true;
                }
            }
            return false;
        }

        private bool CheckSegment(HandJointId from, HandJointId to)
        {
            if (_targets.Count == 0)
            {
                return false;
            }
            _working.TryGetJointPoseInTrackingSpace(from, out Pose start);
            _working.TryGetJointPoseInTrackingSpace(to, out Pose end);
            Pose probePose = ConfigureProbe(_placement.MultiplyPoint3x4(start.position),
                _placement.MultiplyPoint3x4(end.position), Radius(from, to), HandJointUtils.IsFingerTip(to));
            // Unity needs enabled query geometry. No physics step occurs in this synchronous scope.
            _probe.enabled = true;
            try
            {
                foreach (Collider target in _targets)
                {
                    if (Physics.ComputePenetration(_probe, probePose.position, probePose.rotation, target,
                        target.transform.position, target.transform.rotation, out _, out float depth)
                        && depth > Configuration.ContactTolerance)
                    {
                        return true;
                    }
                }
                return false;
            }
            finally
            {
                _probe.enabled = false;
            }
        }

        private Pose ConfigureProbe(Vector3 start, Vector3 end, float radius, bool fingertip)
        {
            Vector3 direction = end - start;
            float length = direction.magnitude;
            direction = direction.normalized;
            // Tip capsules end at the tip rather than extending past it.
            float spineLength = fingertip ? Mathf.Max(0f, length - radius) : length;
            _probe.radius = radius;
            _probe.height = spineLength + 2f * radius;
            Vector3 center = start + direction * (spineLength * 0.5f);
            Quaternion rotation = Quaternion.FromToRotation(Vector3.forward, direction);
            return new Pose(center, rotation);
        }

        private float Radius(HandJointId from, HandJointId to)
        {
            float? a = _working.GetJoint(from).Radius;
            float? b = _working.GetJoint(to).Radius;
            return (a.HasValue || b.HasValue ? Mathf.Max(a ?? 0f, b ?? 0f) : Configuration.FallbackFingerRadius)
                * _maximumScale;
        }

        private void EnsureProbe()
        {
            if (_probe != null)
            {
                return;
            }
            GameObject probe = new GameObject(nameof(HandGrabPoseCollisionHand) + " Probe")
            {
                hideFlags = HideFlags.HideAndDontSave
            };
            _probe = probe.AddComponent<CapsuleCollider>();
            _probe.hideFlags = HideFlags.HideAndDontSave;
            _probe.enabled = false;
            _probe.isTrigger = true;
            _probe.direction = 2;
            _probe.center = Vector3.zero;
        }

        public void Dispose()
        {
            WhenHandUpdated = null;
            if (_probe != null)
            {
                _probe.enabled = false;
                if (Application.isPlaying)
                {
                    UnityEngine.Object.Destroy(_probe.gameObject);
                }
                else
                {
                    UnityEngine.Object.DestroyImmediate(_probe.gameObject);
                }
                _probe = null;
            }
            _targets.Clear();
        }
    }
}
