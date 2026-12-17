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

namespace Meta.XR.Interaction.Events
{
    /// <summary>
    /// Owner-created connector that re-exposes the control surface
    /// (<see cref="Send"/>, <see cref="Disconnect"/>, <see cref="TearDown"/>) of the restricted
    /// <see cref="InteractionConnector"/> base. Owners instantiate this and keep it privately,
    /// handing out the base type to peers so only the owner can drive the connector.
    /// </summary>
    public class ManagedInteractionConnector : InteractionConnector
    {
        public ManagedInteractionConnector(ulong sourceId)
        {
            SourceId = sourceId;
        }

        /// <summary>
        /// Runs send observers, then delivers the already-rented event to the peer connected after
        /// those observers return. Observer exceptions propagate to the caller.
        /// </summary>
        /// <param name="evt">The caller-owned event to send synchronously. This method does not release it.</param>
        /// <returns><c>true</c> if the event was delivered.</returns>
        public bool Send(InteractionEvent evt) => SendCore(evt);

        /// <summary>
        /// Disconnects this connector and its peer without sending an interaction event. Observers
        /// survive, so the connector can be reconnected later.
        /// </summary>
        public void Disconnect() => DisconnectCore();

        /// <summary>
        /// Drops every observer. Call this when the owner retires a connector it will not reuse;
        /// observers do not need to unregister themselves. Safe to call from a
        /// <see cref="WhenDisconnected"/> handler.
        /// </summary>
        public void TearDown() => TearDownCore();
    }
}
