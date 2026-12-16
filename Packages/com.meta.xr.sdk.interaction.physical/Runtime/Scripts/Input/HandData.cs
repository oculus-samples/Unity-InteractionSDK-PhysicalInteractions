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
using Oculus.Interaction;
using Oculus.Interaction.Input;
using UnityEngine;
namespace Meta.XR.Interaction.Input
{
    // Similar concept to World/Local space in Unity.
    public enum JointSpace
    {
        /// <summary>
        /// All joint poses are in tracking space coordinates.
        /// </summary>
        TrackingSpace,

        /// <summary>
        /// Each joint pose is relative to its parent joint in the skeleton hierarchy.
        /// The wrist joint is always relative to tracking space since it has no parent.
        /// </summary>
        ParentSpace,
    }

    /// <summary>
    /// Core hand data container storing skeletal joint data aligned with the OpenXR 26-joint standard.
    /// Joints are stored at real-world scale in the declared <see cref="JointSpace"/>.
    /// </summary>
    [Serializable]
    public class HandData
    {
        [SerializeField] Handedness _handedness;
        [SerializeField] JointSpace _jointSpace;
        [SerializeField] HandJoint[] _joints;

        public HandData(Handedness handedness = Handedness.Left)
        {
            _handedness = handedness;
            _jointSpace = JointSpace.TrackingSpace;
            _joints = new HandJoint[(int)HandJointId.HandEnd];
        }

        public Handedness Handedness
        {
            get => _handedness;
            set => _handedness = value;
        }

        public JointSpace JointSpace
        {
            get => _jointSpace;
            internal set => _jointSpace = value;
        }

        public HandJoint GetJoint(HandJointId id) => _joints[(int)id];

        // Performance method: Returns a read-only reference directly into the backing array,
        // avoiding a ~60-byte struct copy per access. Use in hot loops where you only want to read joints.
        public ref readonly HandJoint GetJointAsReadonlyReference(HandJointId id) => ref _joints[(int)id];

        public void SetJoint(HandJointId id, in HandJoint joint) => _joints[(int)id] = joint;

        public void CopyFrom(HandData other)
        {
            _handedness = other._handedness;
            _jointSpace = other._jointSpace;
            other._joints.AsSpan().CopyTo(_joints);
        }

        #region Coordinate Space Conversion

        /// <summary>
        /// Converts joint poses between tracking-space (absolute) and parent-relative coordinates.
        /// </summary>
        public void SetJointSpace(JointSpace target)
        {
            if (_jointSpace == target) return;

            var joints = _joints;
            var parentList = HandJointUtils.JointParentList;

            if (target == JointSpace.TrackingSpace)
            {
                // Forward iteration: parents are already in tracking space when we reach children.
                // HandPalm is the one joint whose parent (the wrist) sits at a higher index than
                // itself. That is safe only because the wrist is the hierarchy root and is never
                // transformed here, so it is always already in tracking space.
                for (var i = (int)HandJointId.HandStart;
                         i < (int)HandJointId.HandEnd;
                         i++)
                {
                    var parentId = parentList[i];
                    if (parentId == HandJointId.Invalid)
                    {
                        continue;
                    }

                    ref var joint = ref joints[i];
                    ref readonly var parent = ref joints[(int)parentId];

                    if (parent.HasPose && joint.HasPose)
                    {
                        var jointPose = joint.Pose.Value;
                        var parentPose = parent.Pose.Value;
                        joint.SetPose(PoseUtils.Multiply(in parentPose, in jointPose));
                    }
                    else
                    {
                        joint.Pose = null;
                    }

                    if (parent.HasPose && joint.HasTwist)
                    {
                        var parentRotation = parent.Pose.Value.rotation;
                        joint.SetTwist(parentRotation * joint.Twist.Value);
                    }
                }
            }
            else
            {
                // Backward iteration: parents are still in tracking space when children read them.
                for (var i = (int)HandJointId.HandEnd - 1;
                         i >= (int)HandJointId.HandStart;
                         i--)
                {
                    var parentId = parentList[i];
                    if (parentId == HandJointId.Invalid)
                    {
                        continue;
                    }

                    ref var joint = ref joints[i];
                    ref readonly var parent = ref joints[(int)parentId];

                    if (parent.HasPose && joint.HasPose)
                    {
                        var jointPose = joint.Pose.Value;
                        var parentPose = parent.Pose.Value;
                        joint.SetPose(PoseUtils.Delta(in parentPose, in jointPose));
                    }
                    else
                    {
                        joint.Pose = null;
                    }

                    if (parent.HasPose && joint.HasTwist)
                    {
                        var inverseParentRotation = Quaternion.Inverse(parent.Pose.Value.rotation);
                        joint.SetTwist(inverseParentRotation * joint.Twist.Value);
                    }
                }
            }

            _jointSpace = target;
        }

        /// <summary>
        /// The pose of <paramref name="id"/> in tracking space, whatever <see cref="JointSpace"/>
        /// this holds.
        /// </summary>
        /// <remarks>
        /// In <see cref="JointSpace.ParentSpace"/> a joint is stated relative to its parent, so
        /// this composes up the chain to the wrist, which sits in tracking space either way.
        /// Unlike <see cref="SetJointSpace"/> it converts nothing in place, so a consumer holding
        /// another component's hand can call it.
        /// </remarks>
        public bool TryGetJointPoseInTrackingSpace(HandJointId id, out Pose pose)
        {
            pose = Pose.identity;

            if (id < HandJointId.HandStart || id >= HandJointId.HandEnd)
            {
                return false;
            }

            ref readonly var joint = ref _joints[(int)id];
            if (!joint.HasPose)
            {
                return false;
            }

            var result = joint.Pose.Value;

            if (_jointSpace == JointSpace.ParentSpace)
            {
                var parentList = HandJointUtils.JointParentList;
                for (var parentId = parentList[(int)id];
                         parentId != HandJointId.Invalid;
                         parentId = parentList[(int)parentId])
                {
                    ref readonly var parent = ref _joints[(int)parentId];
                    if (!parent.HasPose)
                    {
                        return false;
                    }

                    var parentPose = parent.Pose.Value;
                    result = PoseUtils.Multiply(in parentPose, in result);
                }
            }

            pose = result;
            return true;
        }

        /// <summary>
        /// Rebases joint poses from one tracking space onto another.
        /// </summary>
        /// <remarks>
        /// The wrist is always rebased, since it is the hierarchy root and is expressed in tracking
        /// space whatever <see cref="JointSpace"/> says. The remaining joints are only rebased in
        /// <see cref="JointSpace.TrackingSpace"/>; in parent space they are relative to their parent
        /// and a change of tracking space does not move them.
        /// </remarks>
        public void ChangeTrackingSpace(Transform from, Transform to)
        {
            if (from == null || to == null || from == to)
            {
                return;
            }

            // Rotating the twist is the whole conversion. The two spaces are assumed mutually
            // static, so there is no lever-arm term; and a twist is a pair of directions, so it
            // does not pick up the scale that the pose conversion below does.
            Quaternion twistRotation = Quaternion.Inverse(to.rotation) * from.rotation;

            HandJoint[] joints = _joints;
            const int wristIndex = (int)HandJointId.HandWristRoot;
            Rebase(ref joints[wristIndex]);

            if (_jointSpace != JointSpace.TrackingSpace)
            {
                return;
            }

            // Iterate the full range rather than starting past the wrist. HandPalm sits at index 0,
            // below the wrist at index 1, so a "skip the root by starting one later" loop would
            // leave the palm in the old tracking space.
            for (int i = (int)HandJointId.HandStart; i < (int)HandJointId.HandEnd; i++)
            {
                if (i == wristIndex)
                {
                    continue;
                }

                Rebase(ref joints[i]);
            }

            void Rebase(ref HandJoint joint)
            {
                if (joint.HasPose)
                {
                    joint.SetPose(to.InverseTransformPose(from.TransformPose(joint.Pose.Value)));
                }

                if (joint.HasTwist)
                {
                    joint.SetTwist(twistRotation * joint.Twist.Value);
                }
            }
        }

        #endregion

        #region Spatial Operations

        /// <summary>
        /// Uniformly scales all joint positions and radii.
        /// Operates in parent-relative space so only local bone offsets are scaled.
        /// Rotations are preserved.
        /// </summary>
        public void Scale(float factor)
        {
            var original = _jointSpace;
            SetJointSpace(JointSpace.ParentSpace);

            var joints = _joints;
            for (var i = (int)HandJointId.HandStart;
                     i < (int)HandJointId.HandEnd;
                     i++)
            {
                ref var joint = ref joints[i];
                if (joint.HasPose)
                {
                    var pose = joint.Pose.Value;
                    joint.SetPose(new Pose(pose.position * factor, pose.rotation));
                    if (joint.Radius.HasValue)
                        joint.Radius = joint.Radius.Value * factor;
                }
            }

            SetJointSpace(original);
        }

        /// <summary>
        /// Interpolates all joints between two hand states.
        /// Both inputs must have the same handedness.
        /// </summary>
        public static void LerpUnclamped(HandData a, HandData b, float t, HandData result)
        {
            Debug.Assert(a._handedness == b._handedness, "Cannot lerp HandData with different handedness");

            result._handedness = a._handedness;
            result._jointSpace = a._jointSpace;

            var jointsA = a._joints;
            var jointsB = b._joints;
            var jointsResult = result._joints;
            for (var i = (int)HandJointId.HandStart;
                     i < (int)HandJointId.HandEnd;
                     i++)
            {
                jointsResult[i] = HandJoint.LerpUnclamped(in jointsA[i], in jointsB[i], t);
            }
        }

        #endregion

        public override string ToString() => $"{_handedness} HandData";
    }
}
