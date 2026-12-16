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

using Oculus.Interaction;
using UnityEngine;
using HandJointId = Oculus.Interaction.Input.HandJointId;

namespace Meta.XR.Interaction.Input
{
    /// <summary>
    /// Writes hand poses onto a mapped bone hierarchy without participating in hand-data flow.
    /// </summary>
    public static class HandBonePoseWriter
    {
        public static void Write(IHand hand, IHandJointTransforms jointTransforms,
            HandJointMask jointMask)
        {
            if (hand == null)
            {
                return;
            }

            Transform trackingSpace = hand.TrackingSpace;
            if (trackingSpace == null)
            {
                return;
            }

            Write(hand.HandData, jointTransforms, jointMask,
                trackingSpace.localToWorldMatrix, trackingSpace.rotation);
        }

        public static void Write(HandData handData, IHandJointTransforms jointTransforms,
            HandJointMask jointMask, in Matrix4x4 trackingToWorld,
            in Quaternion trackingSpaceRotation)
        {
            if (handData == null || jointTransforms == null)
            {
                return;
            }

            const HandJointId wristId = HandJointId.HandWristRoot;
            if (jointMask.Has(wristId))
            {
                ref readonly HandJoint wrist =
                    ref handData.GetJointAsReadonlyReference(wristId);
                Transform wristTransform = jointTransforms.GetTransform(wristId);
                if (wrist.HasPose && wristTransform != null)
                {
                    Pose worldPose = ToWorldPose(wrist.Pose.Value, trackingToWorld,
                        trackingSpaceRotation);
                    wristTransform.SetPose(worldPose);
                }
            }

            bool parentSpace = handData.JointSpace == JointSpace.ParentSpace;
            for (int i = (int)HandJointId.HandStart; i < (int)HandJointId.HandEnd; i++)
            {
                HandJointId jointId = (HandJointId)i;
                if (jointId == wristId || !jointMask.Has(jointId))
                {
                    continue;
                }

                ref readonly HandJoint joint =
                    ref handData.GetJointAsReadonlyReference(jointId);
                Transform jointTransform = jointTransforms.GetTransform(jointId);
                if (!joint.HasPose || jointTransform == null)
                {
                    continue;
                }

                if (parentSpace)
                {
                    jointTransform.SetPose(joint.Pose.Value, Space.Self);
                }
                else
                {
                    Pose worldPose = ToWorldPose(joint.Pose.Value, trackingToWorld,
                        trackingSpaceRotation);
                    jointTransform.SetPose(worldPose);
                }
            }
        }

        public static Pose ToWorldPose(in Pose trackingSpacePose,
            in Matrix4x4 trackingToWorld, in Quaternion trackingSpaceRotation)
        {
            return new Pose(
                trackingToWorld.MultiplyPoint3x4(trackingSpacePose.position),
                trackingSpaceRotation * trackingSpacePose.rotation);
        }
    }
}
