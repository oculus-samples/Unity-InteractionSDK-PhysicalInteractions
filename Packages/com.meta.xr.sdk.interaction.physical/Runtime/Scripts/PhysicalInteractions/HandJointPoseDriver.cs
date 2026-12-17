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
using Meta.XR.Interaction.Input;
using Oculus.Interaction;
using UnityEngine;
using UnityEngine.Profiling;
using HandJoint = Meta.XR.Interaction.Input.HandJoint;
using HandJointId = Oculus.Interaction.Input.HandJointId;
using HandJointUtils = Oculus.Interaction.Input.HandJointUtils;

namespace Meta.XR.Interaction.PhysicalInteractions
{
    /// <summary>
    /// PD gains for one joint, and how its target is framed.
    /// </summary>
    [Serializable]
    public struct HandJointPoseDriverInfo
    {
        [SerializeField]
        [Tooltip("PD gains tracking the joint's position.")]
        private PDParams _position;

        [SerializeField]
        [Tooltip("PD gains tracking the joint's rotation.")]
        private PDParams _rotation;

        [SerializeField]
        [Tooltip("Track the angle relative to the simulated parent rather than the tracked one, so " +
                 "a blocked wrist does not stretch the fingers.")]
        private bool _makeRelativeToParent;

        [SerializeField]
        [Tooltip("Draw this joint's force and torque.")]
        private bool _debug;

        public HandJointPoseDriverInfo(PDParams position, PDParams rotation,
            bool makeRelativeToParent, bool debug)
        {
            _position = position;
            _rotation = rotation;
            _makeRelativeToParent = makeRelativeToParent;
            _debug = debug;
        }

        /// <summary>PD gains tracking the joint's position.</summary>
        public PDParams Position => _position;

        /// <summary>PD gains tracking the joint's rotation.</summary>
        public PDParams Rotation => _rotation;

        /// <summary>
        /// Whether to track the angle relative to the simulated parent rather than the tracked one.
        /// </summary>
        public bool MakeRelativeToParent => _makeRelativeToParent;

        /// <summary>Whether to draw this joint's force and torque.</summary>
        public bool Debug => _debug;
    }

    /// <summary>
    /// What the driver caches per joint: whichever physics body is on it.
    /// </summary>
    public struct HandJointPoseState
    {
        public ArticulationBody ArticulationBody;
        public Rigidbody Rigidbody;
    }

    /// <summary>
    /// Drives the physics bodies on a hand toward the tracked pose with PD-controlled forces and
    /// torques. The actuator of the active ragdoll.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Nothing here writes a pose. Applying forces rather than positions is what lets the hand be
    /// stopped by the world: it pushes against what it touches, and lags behind tracking for
    /// exactly as long as something is in the way.
    /// </para>
    /// <para>
    /// Reads joints in <see cref="JointSpace.TrackingSpace"/> and works in world space, which is
    /// the frame forces and torques are applied in.
    /// </para>
    /// </remarks>
    [DefaultExecutionOrder(50)]
    public class HandJointPoseDriver :
        HandProcessor<HandJointPoseDriverInfo, HandJointPoseState>
    {
        private const float DebugVectorScale = 0.2f;
        private const float DebugLineThickness = 0.001f;

        private static readonly CustomSampler Sampler =
            CustomSampler.Create($"{nameof(HandJointPoseDriver)} Applying Physics Forces");

        public bool ForcesEnabled { get; set; } = true;

        protected override JointSpace RequiredJointSpace => JointSpace.TrackingSpace;

        // The per-joint state is the two body references, which only change when the joints are
        // rebuilt. Gains are read from the joint configuration at drive time instead.
        protected override bool SkipProcessJoints => true;

        protected override HandJointPoseState InitJoint(HandJointId jointId, Transform jointTransform,
            HandJointPoseDriverInfo driverInfo)
        {
            HandJointPoseState jointState = default;
            jointTransform.TryGetComponent(out jointState.ArticulationBody);
            jointTransform.TryGetComponent(out jointState.Rigidbody);
            return jointState;
        }

        protected virtual void FixedUpdate()
        {
            if (!ForcesEnabled || _jointState == null || !InputHand.HasSkeleton())
            {
                return;
            }

            Sampler.Begin();

            // Resolved once: it cannot change within a physics step, and reading it costs two
            // Unity null checks plus a native transform get.
            Transform trackingSpace = TrackingSpace;

            for (int i = 0; i < _jointState.Length; i++)
            {
                if (!_jointInitialized[i])
                {
                    continue;
                }

                HandJointId jointId = (HandJointId)i;
                ref HandJointPoseState jointState = ref _jointState[i];
                ref readonly HandJoint handJoint = ref HandData.GetJointAsReadonlyReference(jointId);

                HandJointPoseDriverInfo? driverInfo = FindJointInfo(jointId);
                if (!handJoint.HasPose || !driverInfo.HasValue)
                {
                    continue;
                }

                Drive(trackingSpace, jointId, in handJoint, in jointState, driverInfo.Value);
            }

            Sampler.End();
        }

        private void Drive(Transform trackingSpace, HandJointId jointId, in HandJoint handJoint,
            in HandJointPoseState jointState, in HandJointPoseDriverInfo driverInfo)
        {
            PDParams position = driverInfo.Position;
            PDParams rotation = driverInfo.Rotation;
            bool drivesPosition = Drives(position);
            bool drivesRotation = Drives(rotation);

            // Checked before the body is touched: zeroed gains are the normal way to leave a joint
            // undriven, and reading a body's transform and velocities is native interop.
            if (!drivesPosition && !drivesRotation)
            {
                return;
            }

            Transform bodyTransform;
            Vector3 linearVelocity;
            Vector3 angularVelocity;

            if (jointState.ArticulationBody != null)
            {
                ArticulationBody body = jointState.ArticulationBody;
                bodyTransform = body.transform;
                linearVelocity = body.linearVelocity;
                angularVelocity = body.angularVelocity;
            }
            else if (jointState.Rigidbody != null)
            {
                Rigidbody body = jointState.Rigidbody;
                bodyTransform = body.transform;
                linearVelocity = body.linearVelocity;
                angularVelocity = body.angularVelocity;
            }
            else
            {
                return;
            }

            Pose targetPose = TargetPoseOf(trackingSpace, jointId, in handJoint, in driverInfo);
            Twist twist = handJoint.Twist ?? Twist.zero;
            bool debug = driverInfo.Debug;

            if (drivesPosition)
            {
                Vector3 targetVelocity = trackingSpace.TransformDirection(twist.velocity);
                Vector3 force = PDController.ComputeForce(targetPose.position, bodyTransform.position,
                    targetVelocity, linearVelocity, position, PDControllerDebugFlags.None);
                AddForceAtPosition(in jointState, force, bodyTransform.position);
                DrawDebugVector(debug, bodyTransform.position, force, Color.magenta);
            }

            if (drivesRotation)
            {
                Vector3 targetAngularVelocity = trackingSpace.TransformDirection(twist.angularVelocity);
                Vector3 torque = PDController.ComputeTorque(targetPose.rotation, bodyTransform.rotation,
                    targetAngularVelocity, angularVelocity, rotation, PDControllerDebugFlags.None);
                AddTorque(in jointState, torque);
                DrawDebugVector(debug, bodyTransform.position, torque, Color.red);
            }
        }

        private static void AddForceAtPosition(in HandJointPoseState jointState, Vector3 force, Vector3 position)
        {
            if (jointState.ArticulationBody != null)
            {
                jointState.ArticulationBody.AddForceAtPosition(force, position);
            }
            else
            {
                jointState.Rigidbody.AddForceAtPosition(force, position);
            }
        }

        private static void AddTorque(in HandJointPoseState jointState, Vector3 torque)
        {
            if (jointState.ArticulationBody != null)
            {
                jointState.ArticulationBody.AddTorque(torque);
            }
            else
            {
                jointState.Rigidbody.AddTorque(torque);
            }
        }

        /// <summary>
        /// Where this joint is being driven to, in world space.
        /// </summary>
        /// <remarks>
        /// With <see cref="HandJointPoseDriverInfo.MakeRelativeToParent"/> the tracked joint's
        /// angle relative to its tracked parent is reapplied to the parent's <i>simulated</i>
        /// transform. That way a joint whose parent has been stopped by the world is asked to bend
        /// correctly relative to where the parent actually is, rather than to reach a place its
        /// parent can no longer support.
        /// </remarks>
        private Pose TargetPoseOf(Transform trackingSpace, HandJointId jointId, in HandJoint handJoint,
            in HandJointPoseDriverInfo driverInfo)
        {
            if (!driverInfo.MakeRelativeToParent)
            {
                return trackingSpace.TransformPose(handJoint.Pose.Value);
            }

            HandJointId parentJointId = HandJointUtils.JointParentList[(int)jointId];
            if (parentJointId == HandJointId.Invalid)
            {
                return trackingSpace.TransformPose(handJoint.Pose.Value);
            }

            ref readonly HandJoint parentJoint = ref HandData.GetJointAsReadonlyReference(parentJointId);
            if (!parentJoint.HasPose)
            {
                return trackingSpace.TransformPose(handJoint.Pose.Value);
            }

            Transform parentTransform = JointTransforms.GetTransform(parentJointId);
            if (parentTransform == null)
            {
                return trackingSpace.TransformPose(handJoint.Pose.Value);
            }

            Pose parentPose = parentJoint.Pose.Value;
            Pose jointPose = handJoint.Pose.Value;
            return parentTransform.TransformPose(PoseUtils.Delta(in parentPose, in jointPose));
        }

        /// <summary>
        /// Whether these gains ask for anything. Both maxima at zero means the axis is not driven.
        /// </summary>
        private static bool Drives(in PDParams gains) => gains.P.y > 0f || gains.D.y > 0f;

        private static void DrawDebugVector(bool debug, Vector3 origin, Vector3 vector, Color color)
        {
            if (debug)
            {
                DebugDraw.Instance.DrawLine(origin, origin + vector * DebugVectorScale, DebugLineThickness, color);
            }
        }
    }
}
