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
using UnityEngine;
using UnityEngine.Pool;
using Meta.XR.Interaction.Events;

namespace Meta.XR.Interaction
{
    [DisallowMultipleComponent]
    public class Interactable : MonoBehaviour
    {
        private ulong _id = UniqueId.NULL_ID;
        public ulong Id => _id == UniqueId.NULL_ID ? _id = UniqueId.Next(this) : _id;

        #region Connector Bus

        // Each open connection, keyed by this interactable's side of it, with the id of the interactor
        // on the other side.
        private readonly Dictionary<ManagedInteractionConnector, ulong> _connectors = new();

        // Each registered listener with the filter deciding which interactors it receives events from.
        private readonly Dictionary<Action<InteractionEvent>, IInteractionFilter> _listeners = new();

        /// <summary>
        /// Returns whether any registered listener's filter accepts the interactor with id
        /// <paramref name="interactorId"/>. Interactors use this to decide whether this interactable is
        /// a candidate for them: if nothing here wants an interactor's events, that interactor should
        /// not hover this interactable.
        /// </summary>
        /// <remarks>
        /// This is called often, typically every frame for each nearby interactable, and asks each
        /// listener's filter every time, so a change in a filter's answer is reflected immediately. The
        /// interactable itself has no filter and knows nothing about tags or other interactor
        /// properties; every filter belongs to a listener, normally registered by an
        /// <see cref="InteractableElementConnection"/>. An interactable with no listeners accepts no
        /// interactor. See <see cref="IInteractionFilter"/>.
        /// </remarks>
        /// <param name="interactorId">The interactor's <see cref="UniqueId"/>.</param>
        public bool AcceptsInteractor(ulong interactorId)
        {
            foreach (IInteractionFilter filter in _listeners.Values)
            {
                if (Accepts(filter, interactorId))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Synchronously sends a caller-owned event to the interactor whose connection is identified by
        /// <paramref name="connectionId"/>, which is that interactor's id. The event's own
        /// <see cref="InteractionEvent.SourceId"/> is left unchanged; it identifies whoever created the
        /// event, not where it is going. The event is released even when no matching connection exists
        /// or delivery throws, so the caller must not use it after this returns.
        /// </summary>
        /// <param name="connectionId">
        /// The id of the interactor to send to: the <see cref="InteractionEvent.SourceId"/> seen on that
        /// interactor's events.
        /// </param>
        /// <returns><c>true</c> if a matching open connection received the event.</returns>
        internal bool Dispatch(ulong connectionId, InteractionEvent evt)
        {
            using (evt)
            {
                foreach (ManagedInteractionConnector connector in _connectors.Keys)
                {
                    if (connector.IsConnected && connector.ConnectedTo.SourceId == connectionId)
                    {
                        return connector.Send(evt);
                    }
                }

                return false;
            }
        }

        /// <summary>
        /// Opens a connection from an interactor's <paramref name="connector"/>. The connector's
        /// <see cref="InteractionConnector.SourceId"/> must be the interactor's id; it is the id passed
        /// to listeners' filters and the id used to address the connection in
        /// <see cref="Dispatch"/>. Each listener whose filter accepts that id is subscribed to the
        /// connection and receives every event on it until the connection closes.
        /// </summary>
        /// <remarks>
        /// Filters are asked once here, not per event. A listener that only wants one kind of
        /// interactor is simply never subscribed to other interactors' connections. A filter whose
        /// answer changes later does not affect connections that are already open.
        /// </remarks>
        public void ConnectTo(InteractionConnector connector)
        {
            ulong interactorId = connector.SourceId;
            ManagedInteractionConnector targetConnector = new ManagedInteractionConnector(Id);
            targetConnector.WhenDisconnected += () =>
            {
                _connectors.Remove(targetConnector);
                targetConnector.TearDown();
            };
            targetConnector.Connect(connector);
            _connectors.Add(targetConnector, interactorId);

            foreach (var listener in _listeners)
            {
                if (Accepts(listener.Value, interactorId))
                {
                    targetConnector.WhenReceiving += listener.Key;
                }
            }
        }

        /// <summary>
        /// Registers <paramref name="callback"/> to receive events from interactors that
        /// <paramref name="filter"/> accepts, and makes this interactable a candidate for those
        /// interactors (see <see cref="AcceptsInteractor"/>). The listener is subscribed straight away
        /// to every already-open connection its filter accepts.
        /// </summary>
        /// <param name="callback">The listener to register. A listener can only be registered once.</param>
        /// <param name="filter">Which interactors this listener accepts. Null accepts none.</param>
        /// <remarks>
        /// To change a listener's filter, remove it and add it again; that re-evaluates every open
        /// connection with the new filter. Internal so that every listener arrives through an
        /// <see cref="IInteractableElement"/> wired up by a connection component, which keeps the set of
        /// listeners, and so the answer from <see cref="AcceptsInteractor"/>, inspectable.
        /// </remarks>
        internal void AddListener(Action<InteractionEvent> callback, IInteractionFilter filter)
        {
            if (_listeners.ContainsKey(callback))
            {
                throw new InvalidOperationException(
                    $"Listener already added to '{name}'");
            }

            foreach (var connection in _connectors)
            {
                if (Accepts(filter, connection.Value))
                {
                    connection.Key.WhenReceiving += callback;
                }
            }

            _listeners.Add(callback, filter);
        }

        /// <summary>
        /// Unregisters <paramref name="callback"/> and unsubscribes it from every open connection. It no
        /// longer counts towards <see cref="AcceptsInteractor"/>.
        /// </summary>
        internal void RemoveListener(Action<InteractionEvent> callback)
        {
            foreach (ManagedInteractionConnector connector in _connectors.Keys)
            {
                connector.WhenReceiving -= callback;
            }
            _listeners.Remove(callback);
        }

        private static bool Accepts(IInteractionFilter filter, ulong interactorId) =>
            filter != null && filter.Accepts(interactorId);

        private void DestroyConnections()
        {
            ListPool<ManagedInteractionConnector>.Get(out var connectors);
            connectors.AddRange(_connectors.Keys);
            foreach (ManagedInteractionConnector connector in connectors)
            {
                if (connector.IsConnected)
                {
                    InteractionEvent.Rent(Id)
                        .AddCancellationRequest(CancelReason.Destroyed)
                        .Dispatch(connector);
                }
                connector.Disconnect();
            }
            ListPool<ManagedInteractionConnector>.Release(connectors);
            _connectors.Clear();
        }

        #endregion Connector Bus

        protected virtual void OnEnable()
        {
        }

        protected virtual void OnDisable()
        {
            DestroyConnections();
        }

        protected virtual void OnDestroy()
        {
            if (_id != UniqueId.NULL_ID)
            {
                UniqueId.Release(_id);
            }
        }
    }
}
