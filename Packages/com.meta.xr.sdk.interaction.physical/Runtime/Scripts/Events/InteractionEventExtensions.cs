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

namespace Meta.XR.Interaction.Events
{
    /// <summary>
    /// Convenience extension methods for composing and dispatching caller-owned
    /// <see cref="InteractionEvent"/> instances.
    /// </summary>
    public static class InteractionEventExtensions
    {
        public static InteractionEvent AddStateChange(
            this InteractionEvent evt, InteractorState previous, InteractorState next)
        {
            StateChangePayload state = evt.Add<StateChangePayload>();
            state.PreviousState = previous;
            state.NewState = next;
            return evt;
        }

        public static InteractionEvent AddPointer(this InteractionEvent evt, Pose origin, Pose target)
        {
            PointerPayload pointer = evt.Add<PointerPayload>();
            pointer.Origin = origin;
            pointer.Target = target;
            return evt;
        }

        public static InteractionEvent AddCancellationRequest(
            this InteractionEvent evt, CancelReason reason)
        {
            evt.Add<CancelRequestPayload>().Reason = reason;
            return evt;
        }

        /// <summary>
        /// Synchronously sends a caller-owned event through the connector and releases it, even
        /// when delivery throws. The caller must not use the event after this method returns.
        /// </summary>
        /// <returns><c>true</c> if the connected endpoint received the event.</returns>
        public static bool Dispatch(
            this InteractionEvent evt, ManagedInteractionConnector connector)
        {
            using (evt)
            {
                return connector.Send(evt);
            }
        }

    }
}
