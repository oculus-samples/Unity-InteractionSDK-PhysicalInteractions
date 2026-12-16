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

namespace Meta.XR.Interaction
{
    /// <summary>
    /// Utility helpers for filtering interactor candidates.
    /// </summary>
    public static class InteractorFilterHelpers
    {
        /// <summary>
        /// Returns the default interaction filter predicate for the given interactor. It accepts an
        /// interactable only if it is active and at least one of its event listeners' filters accepts
        /// this interactor's id (see <see cref="Interactable.AcceptsInteractor"/>).
        /// </summary>
        public static Predicate<Interactable> DefaultInteractionFilter(this Interactor interactor)
        {
            return interactable =>
                interactable.isActiveAndEnabled
                && interactable.AcceptsInteractor(interactor.Id);
        }
    }
}
