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
using Oculus.Interaction.Input;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Meta.XR.Interaction.Input
{
    /// <summary>
    /// Presents a Vector2 input action through the IAxis2D contract.
    /// </summary>
    /// <remarks>
    /// The action must provide Vector2 values. Embedded actions are enabled while this component is
    /// active and enabled. Referenced actions remain owned externally, typically by an
    /// <see cref="InputActionsActivator"/>. Disabled or unbound actions read as zero. After
    /// initialization, explicit Value() calls continue to read the action even when this component
    /// is disabled. Action processors are preserved without additional processing here.
    /// </remarks>
    public class InputActionAxis2D : MonoBehaviour, IAxis2D
    {
        [SerializeField]
        [Tooltip("The action providing the axis. Must be a Vector2 control type. Embedded actions are enabled while active; referenced actions must be enabled externally.")]
        private InputActionProperty _axis;

        protected bool _started = false;

        protected virtual void Reset()
        {
            _axis = new InputActionProperty(
                new InputAction("Axis2D", InputActionType.Value, expectedControlType: "Vector2"));
        }

        protected virtual void Start()
        {
            this.BeginStart(ref _started);
            this.AssertField(_axis.action, nameof(_axis));
            this.EndStart(ref _started);
        }

        protected virtual void OnEnable()
        {
            if (_started && _axis.reference == null)
            {
                _axis.action.Enable();
            }
        }

        protected virtual void OnDisable()
        {
            if (_started && _axis.reference == null)
            {
                _axis.action.Disable();
            }
        }

        public Vector2 Value()
        {
            return _started ? _axis.action.ReadValue<Vector2>() : Vector2.zero;
        }

        #region Inject

        public void InjectAllInputActionAxis2D(InputActionProperty axis)
        {
            InjectAxis(axis);
        }

        public void InjectAxis(InputActionProperty axis)
        {
            _axis = axis;
        }

        #endregion Inject
    }
}
