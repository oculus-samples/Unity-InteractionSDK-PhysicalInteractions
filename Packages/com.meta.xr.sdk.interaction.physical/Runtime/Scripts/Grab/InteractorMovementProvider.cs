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
using Meta.XR.Interaction.Events;
using Oculus.Interaction;
using UnityEngine;

namespace Meta.XR.Interaction.Grab
{
    /// <summary>
    /// Owns one interactor's movement and routes outgoing grab payloads through the
    /// interactable's movement provider, or its serialized default selector.
    /// </summary>
    [Serializable]
    public sealed class InteractorMovementProvider : IDisposable
    {
        [SerializeField]
        private SelectorMovementProvider _selectorMovementProvider = new SelectorMovementProvider();

        [NonSerialized] private Interactor _interactor;
        [NonSerialized] private InteractorActiveScope _activeScope;
        [NonSerialized] private IMovementProvider _movementProvider;
        [NonSerialized] private IMovementProvider _activeProvider;
        [NonSerialized] private IMovement _movement;

        public IMovementProvider MovementProvider
        {
            get => _movementProvider;
            set
            {
                if (ReferenceEquals(_activeProvider, _movementProvider))
                {
                    _activeProvider = value;
                }
                _movementProvider = value;
            }
        }

        /// <summary>Initializes after the interactor's connector has been created.</summary>
        public void Initialize(Interactor interactor)
        {
            _interactor = interactor;
            _movementProvider ??= _selectorMovementProvider;
            _activeProvider = _movementProvider;
            _activeScope = new InteractorActiveScope(interactor, Register, Unregister);
        }

        private void Register()
        {
            _interactor.WhenInteractableSet.Action += HandleInteractableSet;
            _interactor.WhenInteractableUnset.Action += HandleInteractableUnset;
            _interactor.Connector.WhenSending += HandleGrabEvent;
            HandleInteractableSet(_interactor.Interactable);
        }

        private void Unregister()
        {
            _interactor.WhenInteractableSet.Action -= HandleInteractableSet;
            _interactor.WhenInteractableUnset.Action -= HandleInteractableUnset;
            _interactor.Connector.WhenSending -= HandleGrabEvent;
            StopMovement();
            _activeProvider = _movementProvider;
        }

        private void HandleInteractableSet(Interactable interactable)
        {
            StopMovement();
            _activeProvider = interactable != null
                && interactable.TryGetComponent(out InteractableMovementProvider provider)
                && provider.TryGetMovementProvider(_interactor.Id, out IMovementProvider movementProvider)
                ? movementProvider : _movementProvider;
        }

        private void HandleInteractableUnset(Interactable interactable)
        {
            StopMovement();
            _activeProvider = _movementProvider;
        }

        private void HandleGrabEvent(InteractionEvent evt)
        {
            if (!evt.TryGet(out PointerPayload pointer))
            {
                return;
            }
            if (evt.TryGet(out StateChangePayload state))
            {
                if (state.PreviousState == InteractorState.Hover && state.NewState == InteractorState.Select)
                {
                    StopMovement();
                    _movement = _activeProvider?.CreateMovement();
                    if (_movement != null)
                    {
                        _movement.StopAndSetPose(pointer.Target);
                        _movement.MoveTo(pointer.Origin);
                        pointer.Target = _movement.Pose;
                    }
                }
                else if (state.PreviousState == InteractorState.Select && state.NewState == InteractorState.Hover)
                {
                    if (_movement != null)
                    {
                        // Grabbable applies the release target as a final Move before Unselect.
                        pointer.Target = _movement.Pose;
                    }
                    StopMovement();
                }
                return;
            }
            if (_movement != null)
            {
                _movement.UpdateTarget(pointer.Origin);
                _movement.Tick();
                pointer.Target = _movement.Pose;
            }
        }

        private void StopMovement()
        {
            if (_movement != null)
            {
                _movement.StopAndSetPose(_movement.Pose);
                _movement = null;
            }
        }

        public void Dispose()
        {
            _activeScope?.Dispose();
            _activeScope = null;
            _interactor = null;
        }
    }
}
