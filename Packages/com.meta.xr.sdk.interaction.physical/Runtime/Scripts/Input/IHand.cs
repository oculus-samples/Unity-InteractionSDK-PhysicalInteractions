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


using UnityEngine;
using Oculus.Interaction.Input;
using System;

namespace Meta.XR.Interaction.Input
{
    public interface IHand
    {
        public Transform TrackingSpace { get; }
        public HandData HandData { get; }
        public event Action WhenHandUpdated;
    }

    public static class IHandExtensions
    {
        public static HandJoint GetJoint(this IHand hand, HandJointId id)
            => hand.HandData.GetJoint(id);

        public static ref readonly HandJoint GetJointAsReadonlyReference(this IHand hand, HandJointId id)
            => ref hand.HandData.GetJointAsReadonlyReference(id);

        public static void SetJoint(this IHand hand, HandJointId id, in HandJoint joint)
            => hand.HandData.SetJoint(id, joint);

        public static void CopyFrom(this IHand hand, IHand other)
            => hand.HandData.CopyFrom(other.HandData);

        public static void SetJointSpace(this IHand hand, JointSpace target)
            => hand.HandData.SetJointSpace(target);

        public static void Scale(this IHand hand, float factor)
            => hand.HandData.Scale(factor);

        public static bool HasSkeleton(this IHand hand)
            => hand.HandData != null &&
               hand.HandData.GetJointAsReadonlyReference(HandJointId.HandWristRoot).HasPose;

        public static bool TryGetJointPoseInTrackingSpace(this IHand hand, HandJointId id, out Pose pose)
            => hand.HandData.TryGetJointPoseInTrackingSpace(id, out pose);

        public static void ClearSkeleton(this IHand hand, bool deepClear = false)
        {
            if (!deepClear)
            {
                hand.HandData.SetJoint(HandJointId.HandWristRoot, new HandJoint(HandJointId.HandWristRoot));
            }
            else
            {
                for (HandJointId i = HandJointId.HandStart; i < HandJointId.HandEnd; i++)
                {
                    hand.HandData.SetJoint(i, new HandJoint(i));
                }
            }
        }

        public static bool TryGetRootPose(this IHand hand, out Pose pose)
        {
            Pose? wrist = hand.HandData.GetJointAsReadonlyReference(HandJointId.HandWristRoot).Pose;
            if (wrist.HasValue)
            {
                pose = hand.TrackingSpace != null ? hand.TrackingSpace.TransformPose(wrist.Value) : wrist.Value;
                return true;
            }
            pose = Pose.identity;
            return false;
        }
    }
}
