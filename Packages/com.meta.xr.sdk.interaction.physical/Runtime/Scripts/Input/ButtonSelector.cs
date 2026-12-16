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
using UnityEngine;
using UnityEngine.InputSystem;

namespace Meta.XR.Interaction.Input
{
    /// <summary>
    /// Selects while a button action is pressed.
    /// </summary>
    /// <remarks>
    /// Embedded actions are enabled while this component is active and enabled. Referenced actions
    /// remain owned externally, typically by an <see cref="InputActionsActivator"/>.
    /// </remarks>
    public class ButtonSelector : MonoBehaviour, ISelector
    {
        [SerializeField]
        [Tooltip("The action whose press drives selection. Must be a Button control type. Embedded actions are enabled while active; referenced actions must be enabled externally.")]
        private InputActionProperty _button;

        public event Action WhenSelected = delegate { };
        public event Action WhenUnselected = delegate { };

        private bool _selected = false;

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
            if (_started)
            {
                _button.action.performed += HandleButtonChanged;
                _button.action.canceled += HandleButtonChanged;
                if (_button.reference == null)
                {
                    _button.action.Enable();
                }
                SetSelected(_button.action.IsPressed());
            }
        }

        protected virtual void OnDisable()
        {
            if (_started)
            {
                _button.action.performed -= HandleButtonChanged;
                _button.action.canceled -= HandleButtonChanged;
                if (_button.reference == null)
                {
                    _button.action.Disable();
                }

                SetSelected(false);
            }
        }

        private void HandleButtonChanged(InputAction.CallbackContext context)
        {
            // Unity can cancel an action before clearing its pressed state.
            SetSelected(!context.canceled && context.action.IsPressed());
        }

        private void SetSelected(bool selected)
        {
            if (_selected == selected)
            {
                return;
            }

            _selected = selected;
            if (_selected)
            {
                WhenSelected();
            }
            else
            {
                WhenUnselected();
            }
        }

        #region Inject

        public void InjectAllButtonSelector(InputActionProperty button)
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
