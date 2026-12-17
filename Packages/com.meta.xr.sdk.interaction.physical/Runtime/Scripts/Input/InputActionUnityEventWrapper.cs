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
using UnityEngine.Events;
using UnityEngine.InputSystem;

namespace Meta.XR.Interaction.Input
{
    /// <summary>
    /// Forwards an input action's performed callbacks to a parameterless Unity event.
    /// </summary>
    /// <remarks>
    /// The action can be embedded or referenced and may use any action or control type.
    /// Its configured interactions determine when it performs. Embedded actions are enabled while
    /// this component is active and enabled. Referenced actions remain owned externally.
    /// </remarks>
    public class InputActionUnityEventWrapper : MonoBehaviour
    {
        [SerializeField]
        [Tooltip("The action whose performed callbacks invoke the event. Embedded actions are enabled while active; referenced actions must be enabled externally.")]
        private InputActionProperty _action;

        [SerializeField]
        [Tooltip("Invoked once per performed callback while this component is active and enabled.")]
        private UnityEvent _whenPerformed = new UnityEvent();

        public UnityEvent WhenPerformed => _whenPerformed;

        protected bool _started = false;

        protected virtual void Start()
        {
            this.BeginStart(ref _started);
            this.AssertField(_action.action, nameof(_action));
            this.EndStart(ref _started);
        }

        protected virtual void OnEnable()
        {
            if (_started)
            {
                _action.action.performed += HandlePerformed;
                if (_action.reference == null)
                {
                    _action.action.Enable();
                }
            }
        }

        protected virtual void OnDisable()
        {
            if (_started)
            {
                _action.action.performed -= HandlePerformed;
                if (_action.reference == null)
                {
                    _action.action.Disable();
                }
            }
        }

        private void HandlePerformed(InputAction.CallbackContext context)
        {
            _whenPerformed.Invoke();
        }

        #region Inject

        public void InjectAllInputActionUnityEventWrapper(InputActionProperty action)
        {
            InjectAction(action);
        }

        public void InjectAction(InputActionProperty action)
        {
            _action = action;
        }

        public void InjectOptionalWhenPerformed(UnityEvent whenPerformed)
        {
            _whenPerformed = whenPerformed;
        }

        #endregion Inject
    }
}
