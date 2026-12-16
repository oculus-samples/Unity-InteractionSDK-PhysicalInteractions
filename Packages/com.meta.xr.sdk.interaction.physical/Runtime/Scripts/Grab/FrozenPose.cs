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
using Meta.XR.Interaction.Input;
using System;
using UnityEngine;

namespace Meta.XR.Interaction.Grab
{
    /// <summary>
    /// <see cref="GetPoseDelegate"/> decorator that captures a wrist-relative
    /// offset from a wrapped <see cref="GetPoseDelegate"/> at the moment a
    /// wrapping <see cref="Interactor"/> selects, and reapplies that offset
    /// against the live wrist pose while the interactor is selecting.
    ///
    /// The captured offset is cleared on unselect, after which calls to
    /// <see cref="GetPose"/> pass through to the wrapped source. This
    /// produces a drift-free grab origin during select (the source pose
    /// remains stable relative to the wrist as the user closes the hand or
    /// shifts the wrist mid-grab), without altering source-pose semantics
    /// during hover.
    /// </summary>
    public class FrozenPose : IDisposable
    {
        private readonly Interactor _interactor;
        private readonly GetPoseDelegate _source;
        private readonly IHand _hand;
        private readonly InteractorActiveScope _activeScope;

        private Pose _wristToSourceOffset = Pose.identity;
        private bool _hasFrozenOffset;

        public FrozenPose(Interactor interactor, GetPoseDelegate source, IHand hand)
        {
            _interactor = interactor;
            _source = source;
            _hand = hand;

            _activeScope = new InteractorActiveScope(_interactor, Register, Unregister);
        }

        private void Register()
        {
            _interactor.WhenInteractableSelected.Action += HandleInteractableSelected;
            _interactor.WhenInteractableUnselected.Action += HandleInteractableUnselected;
        }

        private void Unregister()
        {
            _interactor.WhenInteractableSelected.Action -= HandleInteractableSelected;
            _interactor.WhenInteractableUnselected.Action -= HandleInteractableUnselected;
        }

        public void Dispose()
        {
            _activeScope.Dispose();
        }

        private void HandleInteractableSelected(Interactable interactable)
        {
            _hand.TryGetRootPose(out Pose wristPose);
            _wristToSourceOffset = PoseUtils.Delta(wristPose, _source());
            _hasFrozenOffset = true;
        }

        private void HandleInteractableUnselected(Interactable interactable)
        {
            _hasFrozenOffset = false;
        }

        /// <summary>
        /// Returns the wrist-anchored source pose while selecting (the captured
        /// offset reapplied to the live wrist pose); otherwise passes through to
        /// the wrapped source.
        /// </summary>
        public Pose GetPose()
        {
            if (_hasFrozenOffset)
            {
                _hand.TryGetRootPose(out Pose wristPose);
                return PoseUtils.Multiply(wristPose, _wristToSourceOffset);
            }
            return _source();
        }
    }
}
