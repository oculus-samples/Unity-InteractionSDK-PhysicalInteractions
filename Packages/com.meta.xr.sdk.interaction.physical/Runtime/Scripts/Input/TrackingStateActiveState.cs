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
using UnityEngine.InputSystem;
using UnityEngine.XR;

namespace Meta.XR.Interaction.Input
{
    /// <summary>
    /// Active while a tracking state action reports every flag in <see cref="RequiredState"/>.
    /// </summary>
    /// <remarks>
    /// The action carries <see cref="InputTrackingState"/> bits as an Integer, the same control
    /// the Input System's TrackedPoseDriver reads. As there, an action embedded in the property
    /// is enabled by this component, while a referenced action is left to whoever owns its asset.
    /// A disabled or unbound action reads as zero, so this is inactive until it resolves.
    /// </remarks>
    public class TrackingStateActiveState : MonoBehaviour, IActiveState
    {
        [SerializeField]
        [Tooltip("The action carrying the device's InputTrackingState flags. Must be an Integer control type.")]
        private InputActionProperty _trackingState;

        [SerializeField]
        [Tooltip("The flags that must all be tracked for this to be active.")]
        private InputTrackingState _requiredState =
            InputTrackingState.Position | InputTrackingState.Rotation;

        public InputTrackingState RequiredState
        {
            get => _requiredState;
            set => _requiredState = value;
        }

        protected InputAction TrackingStateAction => _trackingState.action;

        public virtual bool Active
        {
            get
            {
                if (!_started)
                {
                    return false;
                }

                var state = (InputTrackingState)_trackingState.action.ReadValue<int>();
                return (state & _requiredState) == _requiredState;
            }
        }

        protected bool _started = false;

        protected virtual void Reset()
        {
            _trackingState = new InputActionProperty(
                new InputAction("Tracking State", expectedControlType: "Integer"));
        }

        protected virtual void Start()
        {
            this.BeginStart(ref _started);
            this.AssertField(_trackingState.action, nameof(_trackingState));
            this.EndStart(ref _started);
        }

        protected virtual void OnEnable()
        {
            if (_started && _trackingState.reference == null)
            {
                _trackingState.action.Enable();
            }
        }

        protected virtual void OnDisable()
        {
            if (_started && _trackingState.reference == null)
            {
                _trackingState.action.Disable();
            }
        }

        #region Inject

        public void InjectAllTrackingStateActiveState(InputActionProperty trackingState)
        {
            InjectTrackingState(trackingState);
        }

        public void InjectTrackingState(InputActionProperty trackingState)
        {
            _trackingState = trackingState;
        }

        #endregion Inject
    }
}
