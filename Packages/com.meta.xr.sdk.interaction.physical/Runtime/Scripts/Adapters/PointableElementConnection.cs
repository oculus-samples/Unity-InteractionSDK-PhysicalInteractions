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

namespace Meta.XR.Interaction.Adapters
{
    /// <summary>
    /// Connects legacy <see cref="IPointableElement"/>s, such as Grabbable, to an
    /// <see cref="Interactable"/>, the way <see cref="InteractableElementConnection"/> connects
    /// <see cref="IInteractableElement"/>s.
    /// </summary>
    /// <remarks>
    /// Each entry's interaction events become pointer events whose identifier is the interactor's
    /// id, and a cancel pointer event raised by the element is sent back to that interactor as a
    /// cancellation request.
    /// </remarks>
    [DisallowMultipleComponent]
    public class PointableElementConnection : MonoBehaviour
    {
        [SerializeField]
        private Interactable _interactable;

        [SerializeField]
        private List<PointableElementEntry> _pointableElements = new();

        private readonly List<PointableBridge> _bridges = new();

        protected bool _started = false;

        protected virtual void Start()
        {
            this.BeginStart(ref _started);
            this.AssertField(_interactable, nameof(_interactable));
            this.AssertCollectionItems(_pointableElements, nameof(_pointableElements));
            foreach (PointableElementEntry entry in _pointableElements)
            {
                this.AssertIsTrue(entry.Filter == null || entry.Filter.IsValid,
                    $"'{entry.Element}' uses a Custom filter, but none is assigned, so it receives nothing.");
            }
            this.EndStart(ref _started);
        }

        protected virtual void Reset()
        {
            if (_interactable == null)
            {
                _interactable = GetComponent<Interactable>();
            }
        }

        protected virtual void OnEnable()
        {
            if (_started)
            {
                foreach (PointableElementEntry entry in _pointableElements)
                {
                    var bridge = new PointableBridge(_interactable, entry.Element);
                    _bridges.Add(bridge);
                    bridge.Element.WhenPointerEventRaised += bridge.HandlePointerEventRaised;
                    _interactable.AddListener(bridge.ReceiveInteractionEvent, entry.Filter);
                }
            }
        }

        protected virtual void OnDisable()
        {
            if (_started)
            {
                foreach (PointableBridge bridge in _bridges)
                {
                    _interactable.RemoveListener(bridge.ReceiveInteractionEvent);
                    bridge.Element.WhenPointerEventRaised -= bridge.HandlePointerEventRaised;
                    bridge.Release();
                }
                _bridges.Clear();
            }
        }

        /// <summary>
        /// Replaces the filter of <paramref name="element"/>'s entry, choosing its mode as
        /// <see cref="PointableElementEntry(IPointableElement, IInteractionFilter)"/> does. While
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
        public void SetFilter(IPointableElement element, IInteractionFilter filter)
        {
            int index = _pointableElements.FindIndex(entry => entry.Element == element);
            if (index < 0)
            {
                throw new ArgumentException(
                    $"'{element}' is not an element of this connection.", nameof(element));
            }

            var replacement = new PointableElementEntry(element, filter);
            _pointableElements[index] = replacement;

            PointableBridge bridge = _bridges.Find(candidate => candidate.Element == element);
            if (bridge != null)
            {
                _interactable.RemoveListener(bridge.ReceiveInteractionEvent);
                _interactable.AddListener(bridge.ReceiveInteractionEvent, replacement.Filter);
            }
        }

        /// <summary>
        /// Converts between one entry's interaction events and its element's pointer events.
        /// </summary>
        private sealed class PointableBridge
        {
            private readonly Interactable _interactable;
            private readonly ulong _id = UniqueId.Next();

            public IPointableElement Element { get; }

            public PointableBridge(Interactable interactable, IPointableElement element)
            {
                _interactable = interactable;
                Element = element;
            }

            public void Release() => UniqueId.Release(_id);

            public void ReceiveInteractionEvent(InteractionEvent evt)
            {
                object data = evt.TryGet(out DataPayload dataPayload) ? dataPayload.Data : null;
                if (evt.Has<CancelRequestPayload>())
                {
                    Element.ProcessPointerEvent(new PointerEvent(
                        checked((int)evt.SourceId), PointerEventType.Cancel, Pose.identity, data));
                    return;
                }

                if (!evt.TryGet(out PointerPayload pointer))
                {
                    return;
                }

                PointerEventType type;
                if (evt.TryGet(out StateChangePayload stateChange))
                {
                    if (!TryMapTransition(stateChange.PreviousState, stateChange.NewState, out type))
                    {
                        return;
                    }
                }
                else
                {
                    type = PointerEventType.Move;
                }

                Element.ProcessPointerEvent(
                    new PointerEvent(checked((int)evt.SourceId), type, pointer.Target, data));
            }

            public void HandlePointerEventRaised(PointerEvent evt)
            {
                if (evt.Type != PointerEventType.Cancel)
                {
                    return;
                }

                // Converted before renting, so an invalid identifier cannot leak a rented event.
                ulong interactorId = checked((ulong)evt.Identifier);
                InteractionEvent cancellation = InteractionEvent
                    .Rent(_id)
                    .AddCancellationRequest(CancelReason.Rejected);
                _interactable.Dispatch(interactorId, cancellation);
            }

            private static bool TryMapTransition(
                InteractorState prev, InteractorState next, out PointerEventType type)
            {
                if (prev == InteractorState.Normal && next == InteractorState.Hover)
                {
                    type = PointerEventType.Hover;
                    return true;
                }
                if (prev == InteractorState.Hover && next == InteractorState.Select)
                {
                    type = PointerEventType.Select;
                    return true;
                }
                if (prev == InteractorState.Select && next == InteractorState.Hover)
                {
                    type = PointerEventType.Unselect;
                    return true;
                }
                if (prev == InteractorState.Hover && next == InteractorState.Normal)
                {
                    type = PointerEventType.Unhover;
                    return true;
                }

                type = default;
                return false;
            }
        }

        #region Inject

        /// <summary>
        /// Sets all required dependencies for <see cref="PointableElementConnection"/>.
        /// </summary>
        public void InjectAllPointableElementConnection(Interactable interactable,
            List<PointableElementEntry> pointableElements)
        {
            InjectInteractable(interactable);
            InjectPointableElements(pointableElements);
        }

        /// <summary>
        /// Sets the interactable.
        /// </summary>
        public void InjectInteractable(Interactable interactable)
        {
            _interactable = interactable;
        }

        /// <summary>
        /// Sets the pointable elements.
        /// </summary>
        public void InjectPointableElements(List<PointableElementEntry> pointableElements)
        {
            _pointableElements = pointableElements;
        }

        #endregion
    }

    /// <summary>
    /// Associates a legacy pointable element with the interactors whose events it wants to receive.
    /// The counterpart of <see cref="InteractableElement"/> for <see cref="PointableElementConnection"/>.
    /// </summary>
    [Serializable]
    public struct PointableElementEntry
    {
        [SerializeField, Interface(typeof(IPointableElement))]
        private UnityEngine.Object _element;

        [Tooltip("Which interactors this element wants events from. Unfiltered accepts every " +
                 "interactor, which also lets every interactor hover the interactable.")]
        [SerializeField]
        private InteractionFilter _filter;

        public IPointableElement Element => _element as IPointableElement;

        /// <summary>
        /// Which interactors this element wants events from.
        /// </summary>
        public InteractionFilter Filter => _filter;

        /// <summary>
        /// Creates an entry whose filter is set from <paramref name="filter"/>, as
        /// <see cref="InteractionFilter.Set"/> does.
        /// </summary>
        public PointableElementEntry(IPointableElement element, IInteractionFilter filter)
        {
            _element = element as UnityEngine.Object;
            _filter = new InteractionFilter(filter);
        }
    }
}
