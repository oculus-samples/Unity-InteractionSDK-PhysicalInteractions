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
using Oculus.Interaction;
using System.Collections.Generic;
using UnityEngine;

namespace Meta.XR.Interaction.Grab
{
    /// <summary>
    /// Evaluates a collection of <see cref="IHandGrabPose"/> candidates and
    /// returns the best result pose for a given interactor and grab point.
    /// </summary>    
    public class HandGrabPoseGroup : MonoBehaviour, IHandGrabPose
    {
        [Tooltip("The transform in which this group evaluates its hand grab poses.")]
        [SerializeField]
        private Transform _trackingSpace;

        [Tooltip("The set of hand grab pose providers to evaluate when computing the best grab pose.")]
        [SerializeField, Interface(typeof(IHandGrabPose))]
        private List<MonoBehaviour> _handGrabPoses;

        protected bool _started = false;

        /// <summary>
        /// Evaluates all configured <see cref="IHandGrabPose"/> entries in the
        /// caller-supplied or configured tracking space.
        /// </summary>
        public bool TryCalculateHandGrabPose(ulong identifier, IHand hand, in Pose grabPoint,
            out HandGrabPoseResult result, Transform trackingSpace = null)
        {
            result = default;

            if (trackingSpace == null)
            {
                trackingSpace = _trackingSpace;
            }

            bool found = false;
            for (int i = 0; i < _handGrabPoses.Count; i++)
            {
                IHandGrabPose pose = _handGrabPoses[i] as IHandGrabPose;

                if (pose.TryCalculateHandGrabPose(identifier, hand, grabPoint, out HandGrabPoseResult candidateResult, trackingSpace)
                    && (!found || candidateResult.CompareTo(result) < 0))
                {
                    result = candidateResult;
                    found = true;
                }
            }

            return found;
        }

        /// <summary>
        /// Groups own no single authored shape and do not support direct copying.
        /// Copy the selected result instead; it retains the winning provider.
        /// </summary>
        public bool TryCopyHandData(IHand source, HandData destination, Transform trackingSpace)
        {
            return false;
        }

        #region Editor Events

        protected virtual void Reset()
        {
            _trackingSpace = this.transform;
        }

        #endregion

        protected virtual void Start()
        {
            this.BeginStart(ref _started);
            this.AssertField(_trackingSpace, nameof(_trackingSpace));
            this.EndStart(ref _started);
        }

        #region Inject

        /// <summary>
        /// Sets all required dependencies for <see cref="HandGrabPoseGroup"/>.
        /// </summary>
        public void InjectAllHandGrabPoseGroup(Transform trackingSpace,
            List<MonoBehaviour> handGrabPoses)
        {
            InjectTrackingSpace(trackingSpace);
            InjectHandGrabPoses(handGrabPoses);
        }

        /// <summary>
        /// Sets the transform in which this group evaluates its hand grab poses.
        /// </summary>
        public void InjectTrackingSpace(Transform trackingSpace)
        {
            _trackingSpace = trackingSpace;
        }

        /// <summary>
        /// Sets the list of hand grab pose providers.
        /// </summary>
        public void InjectHandGrabPoses(List<MonoBehaviour> handGrabPoses)
        {
            _handGrabPoses = handGrabPoses;
        }

        #endregion
    }
}
