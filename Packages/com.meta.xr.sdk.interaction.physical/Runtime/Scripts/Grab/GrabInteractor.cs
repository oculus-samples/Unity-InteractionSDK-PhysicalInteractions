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
    /// Interactor responsible for grab interactions. Uses the pointer lifecycle inherited from
    /// <see cref="Interactor"/> while retaining grab-specific candidate and pose providers.
    /// </summary>
    public class GrabInteractor : Interactor
    {
        private TryComputeCandidateDelegate CandidateComputer { get; set; }
        private GetPoseDelegate GrabTargetPoseProvider { get; set; }
        private GetPoseDelegate GrabOriginPoseProvider { get; set; }

        protected override void Start()
        {
            this.BeginStart(ref _started, () => base.Start());
            this.AssertField(Selector, nameof(Selector));
            this.AssertField(CandidateComputer, nameof(CandidateComputer));
            this.AssertField(GrabOriginPoseProvider, nameof(GrabOriginPoseProvider));
            this.AssertField(GrabTargetPoseProvider, nameof(GrabTargetPoseProvider));
            this.EndStart(ref _started);
        }

        protected override Interactable ComputeCandidate()
        {
            if (CandidateComputer(out Interactable bestCandidate))
            {
                return bestCandidate;
            }
            return null;
        }

        protected override Pose ComputePointerOriginPose() => GrabOriginPoseProvider();

        protected override Pose ComputePointerPose() => GrabTargetPoseProvider();

        #region Inject

        /// <summary>
        /// Sets all required dependencies for <see cref="GrabInteractor"/>.
        /// </summary>
        public void InjectAllGrabInteractor(TryComputeCandidateDelegate candidateComputer,
            ISelector selector, GetPoseDelegate originPoseProvider, GetPoseDelegate targetPoseProvider)
        {
            InjectCandidateComputer(candidateComputer);
            InjectSelector(selector);
            InjectOriginPoseProvider(originPoseProvider);
            InjectTargetPoseProvider(targetPoseProvider);
        }

        /// <summary>
        /// Sets the best-candidate computer.
        /// </summary>
        public void InjectCandidateComputer(TryComputeCandidateDelegate candidateComputer)
        {
            CandidateComputer = candidateComputer;
        }

        /// <summary>
        /// Sets the selector.
        /// </summary>
        public void InjectSelector(ISelector selector)
        {
            Selector = selector;
        }

        /// <summary>
        /// Sets the grab origin pose provider.
        /// </summary>
        public void InjectOriginPoseProvider(GetPoseDelegate originPoseProvider)
        {
            GrabOriginPoseProvider = originPoseProvider;
        }

        /// <summary>
        /// Sets the grab target pose provider.
        /// </summary>
        public void InjectTargetPoseProvider(GetPoseDelegate targetPoseProvider)
        {
            GrabTargetPoseProvider = targetPoseProvider;
        }

        #endregion
    }
}
