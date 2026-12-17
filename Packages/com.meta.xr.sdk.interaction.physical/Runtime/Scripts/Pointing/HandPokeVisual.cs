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
using UnityEngine;
using HandJointId = Oculus.Interaction.Input.HandJointId;

namespace Meta.XR.Interaction.Pointing
{
    public class HandPokeVisual : IHand
    {
        private HandData _handData;

        public IHand InputHand { get; set; }

        public Transform TrackingSpace => InputHand?.TrackingSpace;

        public HandData HandData => _handData;

        public event Action WhenHandUpdated = delegate { };

        public void Update(bool isPassedSurface, Vector3 origin,
            Vector3 touchPoint, Vector3 touchNormal, float radius)
        {
            if (InputHand == null || !InputHand.HasSkeleton() || !isPassedSurface)
            {
                ClearOutput();
                return;
            }

            if (_handData == null ||
                _handData.Handedness != InputHand.HandData.Handedness)
            {
                _handData = new HandData(InputHand.HandData.Handedness);
            }

            _handData.CopyFrom(InputHand.HandData);
            _handData.SetJointSpace(JointSpace.ParentSpace);

            if (!LimitToSurface(origin, touchPoint, touchNormal, radius))
            {
                ClearOutput();
                return;
            }

            WhenHandUpdated();
        }

        public void ClearOutput()
        {
            if (!this.HasSkeleton())
            {
                return;
            }

            this.ClearSkeleton(deepClear: true);

            WhenHandUpdated();
        }

        private bool LimitToSurface(Vector3 origin, Vector3 touchPoint,
            Vector3 touchNormal, float radius)
        {
            HandJoint wrist = _handData.GetJoint(HandJointId.HandWristRoot);
            if (!wrist.HasPose)
            {
                return false;
            }

            Pose worldPose = TrackingSpace.TransformPose(wrist.Pose.Value);
            Vector3 originToWrist = worldPose.position - origin;
            Vector3 limitedPosition = touchPoint + originToWrist +
                                      radius * touchNormal;

            wrist.SetPose(TrackingSpace.InverseTransformPose(
                new Pose(limitedPosition, worldPose.rotation)));
            _handData.SetJoint(HandJointId.HandWristRoot, wrist);
            return true;
        }
    }
}
