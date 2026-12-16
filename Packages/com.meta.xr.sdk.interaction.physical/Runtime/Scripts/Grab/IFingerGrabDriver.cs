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

namespace Meta.XR.Interaction.Grab
{
    /// <summary>
    /// Unified interface for finger-based grab drivers that combines selection,
    /// pose provision, and candidate result computation. This is the single polymorphic
    /// plug-in point for serialized driver references
    /// (<c>[Interface(typeof(IFingerGrabDriver))]</c>).
    /// </summary>
    public interface IFingerGrabDriver : ISelector
    {
        /// <summary>
        /// Returns the driver's current world-space pose.
        /// </summary>
        Pose GetPose();

        /// <summary>
        /// Computes the finger-grab strength result and target pose for an interactable.
        /// Returns <c>true</c> if the calculation succeeded.
        /// </summary>
        bool TryComputeInteractable(Interactable interactable, out FingerGrabStrengthResult result, out Pose pose);
    }
}
