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

namespace Meta.XR.Interaction.Events
{
    /// <summary>
    /// Restricted, observe-and-connect view of a relationship connector. It pairs directly with a
    /// peer connector and keeps observers attached across reconnects. Holders of this base type can
    /// wire up (<see cref="Connect"/>) and observe
    /// (<see cref="WhenSending"/>, <see cref="WhenReceiving"/>, <see cref="WhenConnected"/>,
    /// <see cref="WhenDisconnected"/>, <see cref="SourceId"/>, <see cref="IsConnected"/>,
    /// <see cref="ConnectedTo"/>) but cannot
    /// drive the connector. The owner that created the connector instantiates
    /// <see cref="ManagedInteractionConnector"/> to access the control surface
    /// (send/disconnect/teardown).
    /// </summary>
    public abstract class InteractionConnector
    {
        /// <summary>
        /// Identity of this connector's owner or context. Unlike <see cref="InteractionEvent.SourceId"/>,
        /// this value is hop-local and does not identify the original emitter of a transported event.
        /// </summary>
        public ulong SourceId { get; set; }

        /// <summary>Whether this connector is currently paired with a connected peer.</summary>
        public bool IsConnected => _isConnected;

        /// <summary>The peer connector this one is wired to, or <c>null</c> when not connected.</summary>
        public InteractionConnector ConnectedTo => _other;

        /// <summary>
        /// Synchronous pre-send observation and enrichment. Observers have no veto return value, but
        /// exceptions propagate and observers may change the connection before delivery.
        /// </summary>
        public event Action<InteractionEvent> WhenSending = delegate { };

        /// <summary>
        /// Synchronous receive observation and enrichment. Observers have no veto return value, but
        /// exceptions propagate to the sender.
        /// </summary>
        public event Action<InteractionEvent> WhenReceiving = delegate { };

        /// <summary>Fires when this connector connects.</summary>
        public event Action WhenConnected = delegate { };

        /// <summary>Fires when this connector disconnects.</summary>
        public event Action WhenDisconnected = delegate { };

        private InteractionConnector _other;
        private bool _isConnected;

        /// <summary>
        /// Wires this connector directly to another connector.
        /// </summary>
        /// <param name="other">The connector to connect to.</param>
        public void Connect(InteractionConnector other)
        {
            if (other == null)
            {
                throw new ArgumentNullException(nameof(other));
            }
            if (IsConnected || other.IsConnected)
            {
                throw new InvalidOperationException("Both connectors must be disconnected before connecting.");
            }

            _other = other;
            other._other = this;
            _isConnected = true;
            other._isConnected = true;

            other.WhenConnected?.Invoke();
            WhenConnected?.Invoke();
        }


        /// <summary>
        /// Runs send observers, then delivers the already-rented event to the peer connected after
        /// those observers return.
        /// </summary>
        /// <param name="evt">The caller-owned event to send synchronously.</param>
        /// <returns><c>true</c> if the event was delivered.</returns>
        protected bool SendCore(InteractionEvent evt)
        {
            if (!_isConnected)
            {
                return false;
            }
            WhenSending.Invoke(evt);
            _other.ReceiveCore(evt);
            return true;
        }

        /// <summary>
        /// Disconnects this connector and its peer without sending an interaction event.
        /// </summary>
        protected void DisconnectCore()
        {
            if (!_isConnected)
            {
                return;
            }

            InteractionConnector other = _other;
            _isConnected = false;
            other._isConnected = false;
            _other = null;
            other._other = null;

            other.WhenDisconnected?.Invoke();
            WhenDisconnected?.Invoke();
        }

        /// <summary>
        /// Drops every observer. Intended for an owner retiring a connector it will not reuse, so
        /// that observers of short-lived connectors do not have to unregister themselves.
        /// </summary>
        protected void TearDownCore()
        {
            WhenSending = delegate { };
            WhenReceiving = delegate { };
            WhenConnected = delegate { };
            WhenDisconnected = delegate { };
        }

        protected void ReceiveCore(InteractionEvent evt)
        {
            WhenReceiving.Invoke(evt);
        }
    }
}
