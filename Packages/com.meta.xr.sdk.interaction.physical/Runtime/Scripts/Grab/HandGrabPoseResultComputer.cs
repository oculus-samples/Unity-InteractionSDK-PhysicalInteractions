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
using Oculus.Interaction.Grab;
using Meta.XR.Interaction.Input;
using UnityEngine;

namespace Meta.XR.Interaction.Grab
{
    /// <summary>
    /// Computes hand-grab snapshots and caches the last successful result for each cycle.
    /// </summary>
    public class HandGrabPoseResultComputer : IDisposable
    {
        private readonly Interactor _interactor;
        private readonly GetPoseDelegate _poseProvider;
        private readonly IHand _hand;
        private readonly Func<Interactable, CandidateData> _candidateLookup;
        private readonly InteractorActiveScope _activeScope;

        private Interactable _cachedInteractable;
        private HandGrabPoseResult _cachedResult;
        private Pose _cachedPose = Pose.identity;

        public HandGrabPoseResultComputer(Interactor interactor, IHand hand, GetPoseDelegate poseProvider)
            : this(interactor, hand, poseProvider, null)
        {
        }

        public HandGrabPoseResultComputer(Interactor interactor, IHand hand, GetPoseDelegate poseProvider,
            Func<Interactable, CandidateData> candidateLookup)
        {
            _interactor = interactor;
            _poseProvider = poseProvider;
            _hand = hand;
            _candidateLookup = candidateLookup;
            _activeScope = new InteractorActiveScope(_interactor, Register, Unregister);
        }

        private void Register()
        {
            ClearCache();
            _interactor.WhenPreprocessed += ClearCache;
            _interactor.WhenInteractableSelected.Action += HandleInteractableSelected;
        }

        private void Unregister()
        {
            _interactor.WhenPreprocessed -= ClearCache;
            _interactor.WhenInteractableSelected.Action -= HandleInteractableSelected;
            ClearCache();
        }

        public void Dispose()
        {
            _activeScope.Dispose();
        }

        private void HandleInteractableSelected(Interactable interactable)
        {
            ClearCache();
        }

        private void ClearCache()
        {
            _cachedInteractable = null;
            _cachedResult = default;
            _cachedPose = Pose.identity;
        }


        /// <summary>
        /// Returns the last successful snapshot for this cycle, or computes it.
        /// Failure returns an invalid default result and <see cref="Pose.identity"/>.
        /// </summary>
        public bool TryComputeInteractable(Interactable interactable, out HandGrabPoseResult result, out Pose pose)
        {
            result = default;
            pose = Pose.identity;
            if (interactable == null)
            {
                return false;
            }
            if (_cachedInteractable != null && _cachedInteractable == interactable && _cachedResult.IsValid)
            {
                result = _cachedResult;
                pose = _cachedPose;
                return true;
            }

            Pose origin = _poseProvider();
            if (!TryComputeResult(interactable, origin, out result, out pose))
            {
                result = default;
                pose = Pose.identity;
                return false;
            }

            Cache(interactable, result, pose);
            return true;
        }

        private void Cache(Interactable interactable, HandGrabPoseResult result, Pose pose)
        {
            _cachedInteractable = interactable;
            _cachedResult = result;
            _cachedPose = pose;
        }

        private bool TryComputeResult(Interactable interactable, in Pose origin,
            out HandGrabPoseResult result, out Pose pose)
        {
            result = default;
            pose = Pose.identity;
            if (interactable.TryGetComponent(out IHandGrabPose calculator))
            {
                if (calculator.TryCalculateHandGrabPose(_interactor.Id, _hand, origin, out result))
                {
                    pose = result.GetTargetPose();
                    return true;
                }
            }

            return TryComputeFallback(interactable, origin, out result, out pose);
        }

        private bool TryComputeFallback(Interactable interactable, in Pose origin,
            out HandGrabPoseResult result, out Pose pose)
        {
            CandidateData candidate = _candidateLookup?.Invoke(interactable);
            if (candidate == null || candidate.Interactable != interactable)
            {
                result = default;
                pose = Pose.identity;
                return false;
            }

            Transform trackingSpace = interactable.transform;
            Pose hitPose = new Pose(candidate.HitPointWorld, origin.rotation);
            Pose targetRoot = trackingSpace.InverseTransformPose(hitPose);
            GrabPoseScore score = new GrabPoseScore(candidate.OriginPoseWorld.position, candidate.HitPointWorld);
            result = new HandGrabPoseResult(trackingSpace, targetRoot, score);
            pose = result.GetTargetPose();
            return true;
        }
    }
}
