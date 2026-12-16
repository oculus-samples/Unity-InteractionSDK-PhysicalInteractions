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
using System.Collections.Generic;
using Oculus.Interaction;
using UnityEngine;
using HandJointId = Oculus.Interaction.Input.HandJointId;

namespace Meta.XR.Interaction.Input
{
    /// <summary>
    /// A single joint-to-bone mapping entry.
    /// </summary>
    [Serializable]
    public struct JointToTransformReference
    {
        [Tooltip("The hand joint this bone represents.")]
        public HandJointId jointId;

        [Tooltip("The bone transform driven by, or read for, this joint.")]
        public Transform jointTransform;
    }

    /// <summary>
    /// Serialized map from <see cref="HandJointId"/> to the bone <see cref="Transform"/>s of a
    /// hand skeleton.
    /// </summary>
    /// <remarks>
    /// The list is pre-populated with all 26 joints so the Inspector shows a labeled slot per
    /// joint. That is the point of the component: addressing bones by joint ID rather than by
    /// position in a flat list means reordering the list cannot silently scramble the hand.
    /// Lookups go through a flat array rebuilt from the list, so <see cref="GetTransform"/> is
    /// O(1) and safe to call in per-joint loops.
    /// </remarks>
    public class HandJointTransforms : MonoBehaviour, IHandJointTransforms
    {
        [SerializeField, Tooltip("Bone transform for each hand joint. Leave a slot empty if " +
            "the skeleton does not have that joint.")]
        private List<JointToTransformReference> _jointTransforms = new List<JointToTransformReference>()
        {
            new JointToTransformReference() { jointId = HandJointId.HandPalm },
            new JointToTransformReference() { jointId = HandJointId.HandWristRoot },
            new JointToTransformReference() { jointId = HandJointId.HandThumb1 },
            new JointToTransformReference() { jointId = HandJointId.HandThumb2 },
            new JointToTransformReference() { jointId = HandJointId.HandThumb3 },
            new JointToTransformReference() { jointId = HandJointId.HandThumbTip },
            new JointToTransformReference() { jointId = HandJointId.HandIndex0 },
            new JointToTransformReference() { jointId = HandJointId.HandIndex1 },
            new JointToTransformReference() { jointId = HandJointId.HandIndex2 },
            new JointToTransformReference() { jointId = HandJointId.HandIndex3 },
            new JointToTransformReference() { jointId = HandJointId.HandIndexTip },
            new JointToTransformReference() { jointId = HandJointId.HandMiddle0 },
            new JointToTransformReference() { jointId = HandJointId.HandMiddle1 },
            new JointToTransformReference() { jointId = HandJointId.HandMiddle2 },
            new JointToTransformReference() { jointId = HandJointId.HandMiddle3 },
            new JointToTransformReference() { jointId = HandJointId.HandMiddleTip },
            new JointToTransformReference() { jointId = HandJointId.HandRing0 },
            new JointToTransformReference() { jointId = HandJointId.HandRing1 },
            new JointToTransformReference() { jointId = HandJointId.HandRing2 },
            new JointToTransformReference() { jointId = HandJointId.HandRing3 },
            new JointToTransformReference() { jointId = HandJointId.HandRingTip },
            new JointToTransformReference() { jointId = HandJointId.HandPinky0 },
            new JointToTransformReference() { jointId = HandJointId.HandPinky1 },
            new JointToTransformReference() { jointId = HandJointId.HandPinky2 },
            new JointToTransformReference() { jointId = HandJointId.HandPinky3 },
            new JointToTransformReference() { jointId = HandJointId.HandPinkyTip },
        };

        private Transform[] _lookup;
        private bool _lookupValid;

        protected virtual void Awake()
        {
            RebuildLookup();
        }

        protected virtual void Start()
        {
            this.AssertCollectionField(_jointTransforms, nameof(_jointTransforms));
        }

        protected virtual void OnValidate()
        {
            // Rebuilt lazily rather than here, so edits mid-frame in the Inspector cost nothing
            // until something actually queries.
            _lookupValid = false;
        }

        public Transform GetTransform(HandJointId jointId)
        {
            if (!_lookupValid)
            {
                RebuildLookup();
            }

            int index = (int)jointId;
            if (index < (int)HandJointId.HandStart || index >= (int)HandJointId.HandEnd)
            {
                return null;
            }

            return _lookup[index];
        }

        private void RebuildLookup()
        {
            int jointCount = (int)HandJointId.HandEnd;
            if (_lookup == null || _lookup.Length != jointCount)
            {
                _lookup = new Transform[jointCount];
            }
            else
            {
                Array.Clear(_lookup, 0, jointCount);
            }

            for (int i = 0; i < _jointTransforms.Count; i++)
            {
                JointToTransformReference reference = _jointTransforms[i];
                int index = (int)reference.jointId;
                if (index < (int)HandJointId.HandStart || index >= (int)HandJointId.HandEnd)
                {
                    continue;
                }

                // First entry wins, so a duplicated joint resolves the same way regardless of
                // how the list is later reordered.
                if (_lookup[index] == null)
                {
                    _lookup[index] = reference.jointTransform;
                }
            }

            _lookupValid = true;
        }

        #region Inject

        public void InjectAllHandJointTransforms(List<JointToTransformReference> jointTransforms)
        {
            InjectJointTransforms(jointTransforms);
        }

        public void InjectJointTransforms(List<JointToTransformReference> jointTransforms)
        {
            _jointTransforms = jointTransforms;
            _lookupValid = false;
        }

        #endregion
    }
}
