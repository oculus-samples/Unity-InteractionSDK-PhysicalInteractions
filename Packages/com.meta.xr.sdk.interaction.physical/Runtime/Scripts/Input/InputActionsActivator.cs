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
    /// This component enables an <see cref="InputActionAsset"/> for as long as it is active, and is
    /// the only thing permitted to disable it. Consumers hold an <see cref="InputActionReference"/>
    /// into the same asset and subscribe to the actions they need.
    /// </summary>
    /// <remarks>
    /// An action's enabled state is shared by every holder of that action and is not reference
    /// counted, so a consumer disabling an action in its own OnDisable would silence every other
    /// consumer of it. Centralising that here is what makes those consumers safe.
    /// </remarks>
    public class InputActionsActivator : MonoBehaviour
    {
        [SerializeField]
        [Tooltip("The action asset to keep enabled.")]
        private InputActionAsset _actions;

        protected bool _started = false;

        protected virtual void Start()
        {
            this.BeginStart(ref _started);
            this.AssertField(_actions, nameof(_actions));
            this.EndStart(ref _started);
        }

        protected virtual void OnEnable()
        {
            if (_started)
            {
                _actions.Enable();
            }
        }

        protected virtual void OnDisable()
        {
            if (_started)
            {
                _actions.Disable();
            }
        }

        #region Inject

        public void InjectActions(InputActionAsset actions)
        {
            _actions = actions;
        }

        #endregion Inject
    }
}
