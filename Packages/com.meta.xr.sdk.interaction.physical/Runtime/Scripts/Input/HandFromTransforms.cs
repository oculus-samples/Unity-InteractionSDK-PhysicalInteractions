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
using HandJointId = Oculus.Interaction.Input.HandJointId;

namespace Meta.XR.Interaction.Input
{
    /// <summary>
    /// Produces an <see cref="IHand"/> by reading a bone hierarchy back out of the scene.
    /// </summary>
    /// <remarks>
    /// The inverse of <see cref="TransformsFromHand"/>, and the way a simulated hand re-enters the
    /// pipeline: something else moves the transforms, this reports where they ended up. The read
    /// happens in <see cref="LateUpdate"/> so it sees the final positions for the frame, which is
    /// why the upstream update is used only as a trigger and its own event is raised afterwards.
    /// </remarks>
    public class HandFromTransforms : HandFilter
    {
        [Header("Transform Source")]
        [SerializeField, Interface(typeof(IHandJointTransforms))]
        [Tooltip("The bone transforms to read, mapped per joint.")]
        private UnityEngine.Object _jointTransforms;

        public IHandJointTransforms JointTransforms { get; private set; }

        [Header("Joint Selection")]
        [SerializeField]
        [Tooltip("Which joints to read back from the transforms. Unselected joints are carried " +
                 "across from the upstream hand unchanged.")]
        private HandJointMask _jointMask = HandJointMask.All;

        private bool _needsUpdate;

        /// <summary>This filter produces its own joint data; the input supplies only timing.</summary>
        protected override bool TransferInputHand => false;

        protected override JointSpace? ForceJointSpace => JointSpace.TrackingSpace;

        protected override void Awake()
        {
            base.Awake();
            if (JointTransforms == null)
            {
                JointTransforms = _jointTransforms as IHandJointTransforms;
            }
        }

        protected override void Start()
        {
            this.BeginStart(ref _started, () => base.Start());
            this.AssertField(JointTransforms, nameof(_jointTransforms));
            this.EndStart(ref _started);
        }

        protected override bool ProcessFilter()
        {
            // Re-seated rather than thrown on: this runs inside the source's event dispatch, so an
            // exception here would abort every subscriber the source had not yet reached.
            if (HandData.Handedness != InputHand.HandData.Handedness)
            {
                HandData.Handedness = InputHand.HandData.Handedness;
            }

            _needsUpdate = true;

            // Vetoes the base event. The joints are not read until LateUpdate, so announcing the
            // hand now would publish last frame's data.
            return false;
        }

        protected virtual void LateUpdate()
        {
            if (!_needsUpdate || JointTransforms == null)
            {
                return;
            }

            _needsUpdate = false;

            // The poses written below are already in tracking space, so the space is declared
            // rather than converted into. Calling SetJointSpace here would treat the contents as
            // parent-relative and apply a transform they never needed. Joints outside the mask are
            // carried over from the input, so this assumes the input is in the same space — which
            // ForceJointSpace pins for this filter and TrackingSpace inherits from the input.
            HandData.JointSpace = JointSpace.TrackingSpace;

            for (int i = (int)HandJointId.HandStart; i < (int)HandJointId.HandEnd; i++)
            {
                HandJointId jointId = (HandJointId)i;

                // Carrying the upstream joint across keeps its id, radius and twist, and carries
                // its validity: a joint the source is not reporting arrives here with no pose and
                // leaves with none, so tracking loss propagates instead of freezing stale data.
                // Every joint is re-read each frame, masked or not — the base class transfers
                // nothing for this filter, so a joint left unwritten would hold whatever the input
                // happened to contain on the first update, for the component's whole life.
                HandJoint joint = InputHand.GetJoint(jointId);

                if (_jointMask.Has(jointId))
                {
                    Transform jointTransform = JointTransforms.GetTransform(jointId);
                    if (joint.HasPose && jointTransform != null)
                    {
                        joint.SetPose(TrackingSpace.InverseTransformPose(jointTransform.GetPose()));
                    }
                }

                HandData.SetJoint(jointId, joint);
            }

            OnHandUpdated();
        }

        #region Inject

        public void InjectAllHandFromTransforms(IHand inputHand, JointSpace jointSpace,
            IHandJointTransforms jointTransforms, HandJointMask jointMask)
        {
            InjectAllHandFilter(inputHand, jointSpace);
            InjectJointTransforms(jointTransforms);
            InjectJointMask(jointMask);
        }

        public void InjectJointTransforms(IHandJointTransforms jointTransforms)
        {
            _jointTransforms = jointTransforms as UnityEngine.Object;
            JointTransforms = jointTransforms;
        }

        public void InjectJointMask(HandJointMask jointMask)
        {
            _jointMask = jointMask;
        }

        #endregion
    }
}
