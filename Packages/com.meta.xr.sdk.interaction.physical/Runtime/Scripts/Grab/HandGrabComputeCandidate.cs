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

using UnityEngine.Pool;

namespace Meta.XR.Interaction.Grab
{
    /// <summary>
    /// Cross-driver hand-grab best-candidate ranker using operation-local snapshots.
    /// </summary>
    public class HandGrabComputeCandidate
    {
        private readonly FingerDriverGroup _fingerDriverGroup;
        private readonly InteractableResultDelegate<HandGrabPoseResult> _handGrabPoseResultComputer;

        public HandGrabComputeCandidate(
            FingerDriverGroup fingerDriverGroup,
            InteractableResultDelegate<HandGrabPoseResult> handGrabPoseResultComputer)
        {
            _fingerDriverGroup = fingerDriverGroup;
            _handGrabPoseResultComputer = handGrabPoseResultComputer;
        }

        /// <summary>
        /// Computes the best hand-grab candidate. Equal results preserve the
        /// first candidate returned by the finger-driver group.
        /// </summary>
        public bool TryComputeBestCandidate(out Interactable bestCandidate)
        {
            bestCandidate = null;
            HandGrabPoseResult bestResult = default;

            ListPool<CandidateData>.Get(out var candidates);
            if (!_fingerDriverGroup.TryComputeBestCandidates(candidates))
            {
                ListPool<CandidateData>.Release(candidates);
                return false;
            }

            bool any = false;
            foreach (CandidateData candidate in candidates)
            {
                if (!_handGrabPoseResultComputer(candidate.Interactable,
                    out HandGrabPoseResult candidateResult, out _))
                {
                    continue;
                }

                if (!any || candidateResult.CompareTo(bestResult) < 0)
                {
                    any = true;
                    bestCandidate = candidate.Interactable;
                    bestResult = candidateResult;
                }
            }
            ListPool<CandidateData>.Release(candidates);
            return any;
        }
    }
}
