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
    /// The reason an interaction cancellation was requested.
    /// </summary>
    public enum CancelReason
    {
        /// <summary>The interaction target or source was destroyed.</summary>
        Destroyed,

        /// <summary>A policy or target decision rejected the interaction.</summary>
        Rejected
    }

    /// <summary>
    /// Payload requesting that an in-progress interaction be cancelled, carrying the reason for the
    /// request.
    /// </summary>
    public class CancelRequestPayload : Payload<CancelRequestPayload>
    {
        /// <summary>The reason the cancellation was requested.</summary>
        public CancelReason Reason;

        /// <inheritdoc/>
        protected override void CopyTo(CancelRequestPayload target)
        {
            target.Reason = Reason;
        }
    }
}
