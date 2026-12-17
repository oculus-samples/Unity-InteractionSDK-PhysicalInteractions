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
using System.Collections.Generic;
using Meta.XR.Interaction.Events;
using Oculus.Interaction;
using UnityEngine;

namespace Meta.XR.Interaction
{
    [DisallowMultipleComponent]
    public class InteractableElementConnection : MonoBehaviour
    {
        [SerializeField]
        private Interactable _interactable;

        [SerializeField]
        private List<InteractableElement> _interactableElements = new();

        protected bool _started = false;

        protected virtual void Start()
        {
            this.BeginStart(ref _started);
            this.AssertField(_interactable, nameof(_interactable));
            this.AssertCollectionItems(_interactableElements, nameof(_interactableElements));
            foreach (InteractableElement entry in _interactableElements)
            {
                this.AssertIsTrue(entry.Filter == null || entry.Filter.IsValid,
                    $"'{entry.Element}' uses a Custom filter, but none is assigned, so it receives nothing.");
            }
            this.EndStart(ref _started);
        }

        protected virtual void Reset()
        {
            _interactable = _interactable ?? GetComponent<Interactable>();
        }

        protected virtual void OnEnable()
        {
            if (_started)
            {
                foreach (InteractableElement entry in _interactableElements)
                {
                    entry.Element.DispatchInteractionEvent += _interactable.Dispatch;
                    _interactable.AddListener(entry.Element.ReceiveInteractionEvent, entry.Filter);
                }
            }
        }

        protected virtual void OnDisable()
        {
            if (_started)
            {
                foreach (InteractableElement entry in _interactableElements)
                {
                    _interactable.RemoveListener(entry.Element.ReceiveInteractionEvent);
                    entry.Element.DispatchInteractionEvent -= _interactable.Dispatch;
                }
            }
        }

        /// <summary>
        /// Replaces the filter of <paramref name="element"/>'s entry, choosing its mode as
        /// <see cref="InteractableElement(IInteractableElement, IInteractionFilter)"/> does. While
        /// enabled, the element is re-registered, so the filter is asked again about every open
        /// connection and the answer applies immediately.
        /// </summary>
        /// <remarks>
        /// Filters are only asked when a connection opens or a listener registers, so this is also the
        /// way to apply a changed answer from the same filter to connections that are already open:
        /// pass the element's current filter again. See <see cref="IInteractionFilter"/>.
        /// </remarks>
        /// <exception cref="ArgumentException">
        /// <paramref name="element"/> is not an element of this connection.
        /// </exception>
        public void SetFilter(IInteractableElement element, IInteractionFilter filter)
        {
            int index = _interactableElements.FindIndex(entry => entry.Element == element);
            if (index < 0)
            {
                throw new ArgumentException(
                    $"'{element}' is not an element of this connection.", nameof(element));
            }

            var replacement = new InteractableElement(element, filter);
            _interactableElements[index] = replacement;

            if (_started && isActiveAndEnabled)
            {
                _interactable.RemoveListener(element.ReceiveInteractionEvent);
                _interactable.AddListener(element.ReceiveInteractionEvent, replacement.Filter);
            }
        }

        #region Inject

        /// <summary>
        /// Sets all required dependencies for <see cref="InteractableElementConnection"/>.
        /// </summary>
        public void InjectAllInteractableElementConnection(Interactable interactable,
            List<InteractableElement> interactableElements)
        {
            InjectInteractable(interactable);
            InjectInteractableElements(interactableElements);
        }

        /// <summary>
        /// Sets the interactable.
        /// </summary>
        public void InjectInteractable(Interactable interactable)
        {
            _interactable = interactable;
        }

        /// <summary>
        /// Sets the interactable elements.
        /// </summary>
        public void InjectInteractableElements(List<InteractableElement> interactableElements)
        {
            _interactableElements = interactableElements;
        }

        #endregion
    }

    /// <summary>
    /// Associates an interactable element with the interactors whose events it wants to receive.
    /// </summary>
    [Serializable]
    public struct InteractableElement
    {
        [SerializeField, Interface(typeof(IInteractableElement))]
        private UnityEngine.Object _element;

        [Tooltip("Which interactors this element wants events from. Unfiltered accepts every " +
                 "interactor, which also lets every interactor hover the interactable.")]
        [SerializeField]
        private InteractionFilter _filter;

        public IInteractableElement Element => _element as IInteractableElement;

        /// <summary>
        /// Which interactors this element wants events from. Filters are the only thing that makes
        /// the owning interactable a candidate for an interactor, so an element whose filter accepts
        /// nothing, or is missing, leaves the interactable inert as far as this element is concerned.
        /// </summary>
        public InteractionFilter Filter => _filter;

        /// <summary>
        /// Creates an entry whose filter is set from <paramref name="filter"/>, as
        /// <see cref="InteractionFilter.Set"/> does.
        /// </summary>
        public InteractableElement(IInteractableElement element, IInteractionFilter filter)
        {
            _element = element as UnityEngine.Object;
            _filter = new InteractionFilter(filter);
        }
    }

    /// <summary>
    /// A reusable endpoint that receives events from an <see cref="Interactable"/> and can send
    /// events back to a specific connected source.
    /// </summary>
    public interface IInteractableElement
    {
        /// <summary>
        /// Dispatches an interaction event to a specific connector and releases it.
        /// </summary>
        /// <returns><c>true</c> if the destination received the event.</returns>
        public delegate bool DispatchInteractionEventDelegate(
            ulong destinationId, InteractionEvent evt);

        /// <summary>
        /// Raised synchronously to transfer a caller-owned event to the connector identified by the
        /// destination id. The registered receiver releases the event, even when delivery fails. The
        /// emitter must not use the event after invocation.
        /// </summary>
        /// <remarks>
        /// This ownership-transfer event is intended to have exactly one registered receiver.
        /// </remarks>
        /// <returns><c>true</c> if the destination received the event.</returns>
        event DispatchInteractionEventDelegate DispatchInteractionEvent;

        /// <summary>
        /// Receives an interaction event synchronously. A receiver that keeps the event beyond this
        /// call must retain it explicitly.
        /// </summary>
        void ReceiveInteractionEvent(InteractionEvent evt);
    }
}
