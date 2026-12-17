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
using Oculus.Interaction;
using UnityEngine;
using Meta.XR.Interaction.Input;

namespace Meta.XR.Interaction.Grab
{
    /// <summary>
    /// Computes a sliding grab target pose, blending between the initial grab
    /// pose and the continuously updated pose.
    /// </summary>
    public class GrabSlide : IDisposable, IDeltaTimeConsumer
    {
        private readonly GrabInteractor _interactor;
        private readonly IHand _hand;
        private readonly InteractableResultDelegate<HandGrabPoseResult> _handGrabPoseResultComputer;
        private HandGrabPoseResult _handGrabPoseResult;
        private Pose _relativePose = Pose.identity;
        private Func<float> _deltaTimeProvider = () => Time.deltaTime;

        private readonly InteractorActiveScope _activeScope;

        public GrabSlide(GrabInteractor interactor, IHand hand,
            InteractableResultDelegate<HandGrabPoseResult> handGrabPoseResultComputer)
        {
            _interactor = interactor;
            _hand = hand;
            _handGrabPoseResultComputer = handGrabPoseResultComputer;
            _activeScope = new InteractorActiveScope(_interactor, Register, Unregister);
        }

        /// <summary>
        /// Returns the current grab target pose, transformed to world space if relative.
        /// </summary>
        public Pose GetPose()
        {
            return _handGrabPoseResult.GetTargetPose(_relativePose);
        }

        public void Dispose()
        {
            _activeScope.Dispose();
        }

        public void SetDeltaTimeProvider(Func<float> deltaTimeProvider)
        {
            _deltaTimeProvider = deltaTimeProvider;
        }

        private void Register()
        {
            _interactor.WhenInteractableSelected.Action += HandleInteractableSelected;
            _interactor.WhenProcessed += HandleProcessed;
            _interactor.WhenInteractableSet.Action += HandleInteractableSet;
            _interactor.WhenInteractableUnset.Action += HandleInteractableUnset;
            _interactor.WhenInteractableUnselected.Action += HandleInteractableUnset;
        }

        private void Unregister()
        {
            _interactor.WhenInteractableUnset.Action -= HandleInteractableUnset;
            _interactor.WhenInteractableSet.Action -= HandleInteractableSet;
            _interactor.WhenInteractableUnselected.Action -= HandleInteractableUnset;
            _interactor.WhenProcessed -= HandleProcessed;
            _interactor.WhenInteractableSelected.Action -= HandleInteractableSelected;
            ClearTarget();
        }

        private void HandleInteractableSet(Interactable interactable)
        {
            UpdateGrabTarget(interactable);
        }

        private void HandleInteractableSelected(Interactable interactable)
        {
            UpdateGrabTarget(interactable);
        }

        private void HandleInteractableUnset(Interactable interactable)
        {
            ClearTarget();
        }

        private void HandleProcessed()
        {
            if (_interactor.State == InteractorState.Hover)
            {
                UpdateGrabTarget(_interactor.Interactable);
            }
            else if (_interactor.State == InteractorState.Select
                && _handGrabPoseResult.SlideStrength > 0f)
            {
                if (_handGrabPoseResult.TryRecalculate(_interactor.Id, _hand, _interactor.PointerOriginPose))
                {
                    float t = 1f - Mathf.Exp(-_handGrabPoseResult.SlideStrength * _deltaTimeProvider());
                    PoseUtils.Lerp(ref _relativePose, _handGrabPoseResult.RelativePose, t);
                }
            }
        }

        private void ClearTarget()
        {
            _handGrabPoseResult = default;
            _relativePose = Pose.identity;
        }

        private void UpdateGrabTarget(Interactable interactable)
        {
            _relativePose = Pose.identity;
            if (_handGrabPoseResultComputer(interactable, out _handGrabPoseResult, out _))
            {
                _relativePose = _handGrabPoseResult.RelativePose;
            }
        }
    }
}
