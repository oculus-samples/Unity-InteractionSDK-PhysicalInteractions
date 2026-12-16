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
using System;
using UnityEngine;
using UnityEngine.Profiling;

namespace Meta.XR.Interaction.Input
{
    /// <summary>
    /// A visual leaf that drives a bone hierarchy from an <see cref="IHand"/>.
    /// </summary>
    [ExecuteAlways]
    public class TransformsFromHand : MonoBehaviour
    {
        [Header("Hand Source")]
        [SerializeField, Interface(typeof(IHand))]
        [Tooltip("The hand whose pose is displayed.")]
        private UnityEngine.Object _inputHand;
        private IHand InputHand { get; set; }

        [Header("Transform Target")]
        [SerializeField, Interface(typeof(IHandJointTransforms))]
        [Tooltip("The bone transforms to write, mapped per joint.")]
        private UnityEngine.Object _jointTransforms;

        public IHandJointTransforms JointTransforms { get; private set; }

        [Header("Joint Selection")]
        [SerializeField]
        [Tooltip("Which joints to write. Excluding joints you do not need saves transform writes.")]
        private HandJointMask _jointMask = HandJointMask.All;

        [NonSerialized]
        protected bool _started = false;

        private static readonly CustomSampler Sampler =
            CustomSampler.Create($"{nameof(TransformsFromHand)}.{nameof(ApplyHandTransforms)}");

#if UNITY_EDITOR
        protected virtual void OnValidate()
        {
            if (!Application.isPlaying)
            {
                UnityEditor.EditorApplication.delayCall -= RewireAfterValidation;
                UnityEditor.EditorApplication.delayCall += RewireAfterValidation;
            }
            void RewireAfterValidation()
            {
                UnityEditor.EditorApplication.delayCall -= RewireAfterValidation;
                if (JointTransforms as UnityEngine.Object != _jointTransforms)
                {
                    InjectJointTransforms(_jointTransforms as IHandJointTransforms);
                }
                if (InputHand as UnityEngine.Object != _inputHand)
                {
                    InjectInputHand(_inputHand as IHand);
                }
            }
        }
#endif

        protected virtual void Awake()
        {
            if (InputHand == null)
            {
                InputHand = _inputHand as IHand;
            }
            if (JointTransforms == null)
            {
                JointTransforms = _jointTransforms as IHandJointTransforms;
            }
        }

        protected virtual void Start()
        {
            this.BeginStart(ref _started);
            this.AssertField(InputHand, nameof(_inputHand));
            this.AssertField(JointTransforms, nameof(_jointTransforms));
            this.EndStart(ref _started);
        }

        protected virtual void OnEnable()
        {
            if (_started)
            {
                InputHand.WhenHandUpdated += HandleHandUpdated;
                HandleHandUpdated();
            }
        }

        protected virtual void OnDisable()
        {
            if (_started)
            {
                InputHand.WhenHandUpdated -= HandleHandUpdated;
            }
        }

        private void HandleHandUpdated()
        {
            ApplyHandTransforms();
        }

        private void ApplyHandTransforms()
        {
            if (InputHand == null || InputHand.HandData == null || JointTransforms == null)
            {
                return;
            }

            Sampler.Begin();
            HandBonePoseWriter.Write(InputHand, JointTransforms, _jointMask);
            Sampler.End();
        }

        #region Inject

        public void InjectAllTransformsFromHand(IHand inputHand,
            IHandJointTransforms jointTransforms, HandJointMask jointMask)
        {
            InjectInputHand(inputHand);
            InjectJointTransforms(jointTransforms);
            InjectJointMask(jointMask);
        }

        public void InjectInputHand(IHand inputHand)
        {
            if (_started && isActiveAndEnabled && InputHand != null)
            {
                InputHand.WhenHandUpdated -= HandleHandUpdated;
            }

            _inputHand = inputHand as UnityEngine.Object;
            InputHand = inputHand;

            if (_started && isActiveAndEnabled && InputHand != null)
            {
                InputHand.WhenHandUpdated += HandleHandUpdated;
                HandleHandUpdated();
            }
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
