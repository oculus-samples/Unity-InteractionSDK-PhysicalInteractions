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

namespace Meta.XR.Interaction.Input
{
    /// <summary>
    /// Active while a button action is pressed.
    /// </summary>
    /// <remarks>
    /// Typically bound to a tracked device's isTracked control. Embedded actions are enabled while
    /// this component is active and enabled. Referenced actions remain owned externally, typically
    /// by an <see cref="InputActionsActivator"/>. Disabled or unbound actions read as not pressed.
    /// </remarks>
    public class ButtonActiveState : MonoBehaviour, IActiveState
    {
        [SerializeField]
        [Tooltip("The action whose press drives this. Must be a Button control type. Embedded actions are enabled while active; referenced actions must be enabled externally.")]
        private InputActionProperty _button;

        public bool Active => _started && _button.action.IsPressed();

        protected bool _started = false;

        protected virtual void Reset()
        {
            _button = new InputActionProperty(
                new InputAction("Button", InputActionType.Button, expectedControlType: "Button"));
        }

        protected virtual void Start()
        {
            this.BeginStart(ref _started);
            this.AssertField(_button.action, nameof(_button));
            this.EndStart(ref _started);
        }

        protected virtual void OnEnable()
        {
            if (_started && _button.reference == null)
            {
                _button.action.Enable();
            }
        }

        protected virtual void OnDisable()
        {
            if (_started && _button.reference == null)
            {
                _button.action.Disable();
            }
        }

        #region Inject

        public void InjectAllButtonActiveState(InputActionProperty button)
        {
            InjectButton(button);
        }

        public void InjectButton(InputActionProperty button)
        {
            _button = button;
        }

        #endregion Inject
    }
}
