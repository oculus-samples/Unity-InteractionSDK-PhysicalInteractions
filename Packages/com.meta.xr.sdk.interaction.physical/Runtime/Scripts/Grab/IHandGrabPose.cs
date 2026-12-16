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

using Meta.XR.Interaction.Input;
using UnityEngine;

namespace Meta.XR.Interaction.Grab
{
    /// <summary>
    /// Computes a hand grab pose and score for a given interactor and grab point.
    /// Implemented by components placed on interactables that provide snapping poses.
    /// </summary>
    public interface IHandGrabPose
    {
        /// <summary>
        /// Attempts to compute the best hand grab pose for the given hand at the
        /// specified grab point, returning an invalid default result on failure.
        /// </summary>
        /// <param name="identifier">The identifier of the requesting interactor.</param>
        /// <param name="hand">The hand requesting the grab pose.</param>
        /// <param name="grabPoint">The world-space grab origin to evaluate against.</param>
        /// <param name="result">The computed evaluation without display-hand geometry,
        /// or an invalid default on failure.</param>
        /// <param name="trackingSpace">The transform in which the authored pose is evaluated,
        /// or <c>null</c> to let the provider choose its configured tracking space.</param>
        /// <returns><c>true</c> if a grab pose was computed; otherwise <c>false</c>.</returns>
        bool TryCalculateHandGrabPose(ulong identifier, IHand hand, in Pose grabPoint,
            out HandGrabPoseResult result, Transform trackingSpace = null);

        /// <summary>
        /// Writes the current authored shape into distinct caller-owned data, with the source's
        /// handedness, parent-space joints, and authored wrist in the supplied tracking space.
        /// Does not rescore, mutate source/authored data, or emit hand updates.
        /// </summary>
        /// <param name="source">The hand whose handedness and current size are requested.</param>
        /// <param name="destination">Distinct caller-owned data to receive the authored shape.</param>
        /// <param name="trackingSpace">The output tracking space. A supplied <c>null</c> means
        /// world space, never the provider's configured tracking space.</param>
        /// <remarks>Source, source data, and destination must be non-null. Destination must not
        /// alias tracked or authored data.</remarks>
        /// <returns>False for unsupported hands, missing required geometry, or unsupported copying.
        /// Callers must not display stale destination data on failure.</returns>
        bool TryCopyHandData(IHand source, HandData destination, Transform trackingSpace);
    }
}
