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
using HandFinger = Oculus.Interaction.Input.HandFinger;
using HandJointUtils = Oculus.Interaction.Input.HandJointUtils;

namespace Meta.XR.Interaction.Pointing
{
    /// <summary>
    /// A poke interactor driven by a hand that also publishes the hand constrained by its poke.
    /// </summary>
    public class HandPokeInteractor : PokeInteractor, IHand
    {
        [SerializeField, Interface(typeof(IHand))]
        [Tooltip("The tracked hand that drives this interactor.")]
        private UnityEngine.Object _inputHand;

        [SerializeField]
        [Tooltip("The finger whose finger tip will be used to poke.")]
        private HandFinger _finger = HandFinger.Index;

        private readonly HandPokeVisual _handVisual = new HandPokeVisual();

        public IHand InputHand
        {
            get => _handVisual.InputHand;
            set
            {
                if (InputHand == value)
                {
                    return;
                }

                if (_started && isActiveAndEnabled && InputHand != null)
                {
                    InputHand.WhenHandUpdated -= HandleHandUpdated;
                }

                _handVisual.InputHand = value;
                _inputHand = value as UnityEngine.Object;

                if (_started && isActiveAndEnabled && InputHand != null)
                {
                    InputHand.WhenHandUpdated += HandleHandUpdated;
                    HandleHandUpdated();
                }
            }
        }

        public Transform TrackingSpace => _handVisual.TrackingSpace;

        public HandData HandData => _handVisual.HandData;

        public event Action WhenHandUpdated
        {
            add => _handVisual.WhenHandUpdated += value;
            remove => _handVisual.WhenHandUpdated -= value;
        }

        protected override void Awake()
        {
            base.Awake();
            if (InputHand == null)
            {
                _handVisual.InputHand = _inputHand as IHand;
            }
        }

        protected override void Start()
        {
            this.BeginStart(ref _started, () => base.Start());
            this.AssertField(InputHand, nameof(_inputHand));
            this.EndStart(ref _started);
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            if (_started)
            {
                InputHand.WhenHandUpdated += HandleHandUpdated;
                HandleHandUpdated();
            }
        }

        protected override void OnDisable()
        {
            if (_started)
            {
                if (InputHand != null)
                {
                    InputHand.WhenHandUpdated -= HandleHandUpdated;
                }

                _handVisual.ClearOutput();
            }

            base.OnDisable();
        }

        protected override void DoPostprocess()
        {
            base.DoPostprocess();
            _handVisual.Update(IsPassedSurface, Origin, TouchPoint, TouchNormal, Radius);
        }

        private void HandleHandUpdated()
        {
            if (InputHand != null && PointTransform != null &&
                InputHand.TryGetJointPoseInTrackingSpace(
                    HandJointUtils.GetHandFingerTip(_finger), out Pose pose))
            {
                PointTransform.SetPose(
                    InputHand.TrackingSpace.TransformPose(pose), Space.World);
            }
        }

        #region Inject

        public void InjectAllHandPokeInteractor(IHand inputHand, HandFinger finger)
        {
            InjectInputHand(inputHand);
            InjectFinger(finger);
        }

        public void InjectInputHand(IHand inputHand)
        {
            InputHand = inputHand;
        }

        public void InjectFinger(HandFinger finger)
        {
            _finger = finger;
        }

        #endregion
    }
}
