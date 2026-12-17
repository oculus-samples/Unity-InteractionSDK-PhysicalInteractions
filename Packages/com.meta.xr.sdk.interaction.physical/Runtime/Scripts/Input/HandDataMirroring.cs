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

using Oculus.Interaction.Input;
using UnityEngine;

namespace Meta.XR.Interaction.Input
{
    internal static class HandDataMirroring
    {
        /// <summary>
        /// Mirrors only the wrist across a plane through the tracking-space origin.
        /// Shared by wrist-only evaluation and full hand mirroring.
        /// </summary>
        public static Pose MirrorWrist(in Pose wrist, Vector3 planeNormal)
        {
            planeNormal = planeNormal.sqrMagnitude < Vector3.kEpsilon ? Vector3.right : planeNormal.normalized;
            return new Pose(Vector3.Reflect(wrist.position, planeNormal),
                HandMirroring.Reflect(wrist.rotation, planeNormal));
        }

        public static void MirrorAcrossPlane(HandData source, HandData target, Vector3 planeNormal)
        {
            JointSpace sourceSpace = source.JointSpace;
            Handedness targetHandedness = source.Handedness == Handedness.Left
                ? Handedness.Right
                : Handedness.Left;

            target.CopyFrom(source);
            target.SetJointSpace(JointSpace.ParentSpace);
            target.Handedness = targetHandedness;

            for (int i = (int)HandJointId.HandStart; i < (int)HandJointId.HandEnd; i++)
            {
                HandJointId jointId = (HandJointId)i;
                HandJoint joint = target.GetJoint(jointId);
                if (!joint.HasPose)
                {
                    continue;
                }

                Pose pose = joint.Pose.Value;
                // Only the wrist is in tracking space; the other joints use hand-local coordinates.
                joint.SetPose(jointId == HandJointId.HandWristRoot
                    ? MirrorWrist(pose, planeNormal)
                    : HandMirroring.Mirror(pose));
                target.SetJoint(jointId, joint);
            }

            target.SetJointSpace(sourceSpace);
        }
    }
}
