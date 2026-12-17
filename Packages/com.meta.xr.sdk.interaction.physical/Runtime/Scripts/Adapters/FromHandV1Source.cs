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
using HandJointId = Oculus.Interaction.Input.HandJointId;
using IHandV1 = Oculus.Interaction.Input.IHand;
using HandJoint = Meta.XR.Interaction.Input.HandJoint;

namespace Meta.XR.Interaction.Adapters
{
    /// <summary>
    /// Presents a v1 <see cref="IHandV1"/> as a v2 <see cref="IHand"/>, so v2 consumers can run
    /// on an existing v1 hand rig unchanged.
    /// </summary>
    /// <remarks>
    /// Joints are re-expressed in <see cref="TrackingSpace"/>. Loss of tracking clears the joint
    /// poses and raises the event once. Radius and twist are not exposed by the v1 interface and
    /// are left unset.
    /// </remarks>
    public class FromHandV1Source : MonoBehaviour, IHand
    {
        [SerializeField, Interface(typeof(IHandV1))]
        [Tooltip("The v1 hand to read joint poses from.")]
        private UnityEngine.Object _hand;
        public IHandV1 Hand { get; private set; }

        [SerializeField]
        [Tooltip("The tracking space to express joints in.")]
        private Transform _trackingSpace;

        private readonly HandData _handData = new HandData();
        private bool _isTracked;

        protected bool _started = false;

        public Transform TrackingSpace => _trackingSpace;

        public HandData HandData => _handData;
        public event Action WhenHandUpdated = delegate { };

        protected virtual void Awake()
        {
            if (Hand == null)
            {
                Hand = _hand as IHandV1;
            }
        }

        protected virtual void Start()
        {
            this.BeginStart(ref _started);
            this.AssertField(Hand, nameof(_hand));
            this.AssertField(_trackingSpace, nameof(_trackingSpace));
            this.EndStart(ref _started);
        }

        protected virtual void OnEnable()
        {
            if (_started)
            {
                Hand.WhenHandUpdated += HandleV1HandUpdated;
                HandleV1HandUpdated();
            }
        }

        protected virtual void OnDisable()
        {
            if (_started)
            {
                Hand.WhenHandUpdated -= HandleV1HandUpdated;
            }
        }

        private void HandleV1HandUpdated()
        {
            if (_handData.Handedness != Hand.Handedness)
            {
                _handData.Handedness = Hand.Handedness;
            }

            if (!Hand.IsTrackedDataValid)
            {
                SetUntracked();
                return;
            }

            for (int i = (int)HandJointId.HandStart; i < (int)HandJointId.HandEnd; i++)
            {
                HandJointId id = (HandJointId)i;
                HandJoint joint = new HandJoint(id);
                if (Hand.GetJointPose(id, out Pose worldPose))
                {
                    joint.SetPose(_trackingSpace.InverseTransformPose(worldPose));
                }
                _handData.SetJoint(id, joint);
            }

            _isTracked = true;
            WhenHandUpdated();
        }

        private void SetUntracked()
        {
            if (!_isTracked)
            {
                return;
            }

            _isTracked = false;
            for (int i = (int)HandJointId.HandStart; i < (int)HandJointId.HandEnd; i++)
            {
                _handData.SetJoint((HandJointId)i, new HandJoint((HandJointId)i));
            }

            WhenHandUpdated();
        }

        #region Inject

        public void InjectAllFromHandV1Source(IHandV1 hand, Transform trackingSpace)
        {
            InjectHand(hand);
            InjectTrackingSpace(trackingSpace);
        }

        public void InjectHand(IHandV1 hand)
        {
            _hand = hand as UnityEngine.Object;
            Hand = hand;
        }

        public void InjectTrackingSpace(Transform trackingSpace)
        {
            _trackingSpace = trackingSpace;
        }

        #endregion
    }
}
