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
using Handedness = Oculus.Interaction.Input.Handedness;
using HandJointId = Oculus.Interaction.Input.HandJointId;
using HandMirroring = Oculus.Interaction.Input.HandMirroring;

namespace Meta.XR.Interaction.Input
{
    /// <summary>
    /// This component drives its transform from a single joint of an <see cref="IHand"/>.
    /// </summary>
    public class HandJointPose : MonoBehaviour
    {
        [SerializeField, Interface(typeof(IHand))]
        [Tooltip("The hand to read the joint from.")]
        private UnityEngine.Object _hand;
        private IHand Hand;

        [SerializeField]
        [Tooltip("The joint this transform follows.")]
        private HandJointId _jointId = HandJointId.HandWristRoot;

        [SerializeField]
        [Tooltip("How much the joint pose is offset, in the joint's own frame.")]
        private Vector3 _positionOffset;

        [SerializeField]
        [Tooltip("How much the joint pose is rotated, in the joint's own frame.")]
        private Quaternion _rotationOffset = Quaternion.identity;

        [SerializeField]
        [Tooltip("When the hand is the left one, mirror the offsets. This allows one pair of " +
            "offsets, authored in right-hand coordinates, to serve both hands.")]
        private bool _mirrorOffsetsForLeftHand = true;

        protected bool _started = false;

        protected virtual void Awake()
        {
            if (Hand == null)
            {
                Hand = _hand as IHand;
            }
        }

        protected virtual void Start()
        {
            this.BeginStart(ref _started);
            this.AssertField(Hand, nameof(Hand));
            this.EndStart(ref _started);
        }

        protected virtual void OnEnable()
        {
            if (_started)
            {
                Hand.WhenHandUpdated += HandleHandUpdated;
                HandleHandUpdated();
            }
        }

        protected virtual void OnDisable()
        {
            if (_started)
            {
                Hand.WhenHandUpdated -= HandleHandUpdated;
            }
        }

        private void HandleHandUpdated()
        {
            if (Hand.TryGetJointPoseInTrackingSpace(_jointId, out Pose pose))
            {
                ApplyOffset(ref pose);
                transform.SetPose(Hand.TrackingSpace.TransformPose(pose), Space.World);
            }
        }

        private void ApplyOffset(ref Pose pose)
        {
            Vector3 position = _positionOffset;
            Quaternion rotation = _rotationOffset;

            if (_mirrorOffsetsForLeftHand && Hand.HandData.Handedness == Handedness.Left)
            {
                position = HandMirroring.Mirror(position);
                rotation = HandMirroring.Mirror(rotation);
            }

            pose.position += pose.rotation * position;
            pose.rotation *= rotation;
        }

        #region Inject

        public void InjectAllHandJointPose(IHand hand, HandJointId jointId,
            Vector3 positionOffset, Quaternion rotationOffset, bool mirrorOffsetsForLeftHand)
        {
            InjectHand(hand);
            InjectJointId(jointId);
            InjectPositionOffset(positionOffset);
            InjectRotationOffset(rotationOffset);
            InjectMirrorOffsetsForLeftHand(mirrorOffsetsForLeftHand);
        }

        public void InjectHand(IHand hand)
        {
            _hand = hand as UnityEngine.Object;
            Hand = hand;
        }

        public void InjectJointId(HandJointId jointId)
        {
            _jointId = jointId;
        }

        public void InjectPositionOffset(Vector3 positionOffset)
        {
            _positionOffset = positionOffset;
        }

        public void InjectRotationOffset(Quaternion rotationOffset)
        {
            _rotationOffset = rotationOffset;
        }

        public void InjectMirrorOffsetsForLeftHand(bool mirrorOffsetsForLeftHand)
        {
            _mirrorOffsetsForLeftHand = mirrorOffsetsForLeftHand;
        }

        #endregion Inject
    }
}
