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
using System.Runtime.CompilerServices;
using Meta.XR.Interaction.Input;
using Oculus.Interaction;
using UnityEngine;
using HandJointId = Oculus.Interaction.Input.HandJointId;
using IHand = Meta.XR.Interaction.Input.IHand;

namespace Meta.XR.Interaction.PhysicalInteractions
{
    /// <summary>
    /// Associates a piece of configuration with a set of joints.
    /// </summary>
    /// <typeparam name="TInfo">The configuration carried for every joint the mask selects.</typeparam>
    [Serializable]
    public struct JointFilter<TInfo> where TInfo : struct
    {
        [SerializeField]
        [Tooltip("The joints this configuration applies to.")]
        private HandJointMask _mask;

        [SerializeField]
        [Tooltip("The configuration applied to the selected joints.")]
        private TInfo _info;

        public JointFilter(HandJointMask mask, TInfo info)
        {
            _mask = mask;
            _info = info;
        }

        /// <summary>
        /// The joints this configuration applies to.
        /// </summary>
        public HandJointMask Mask => _mask;

        /// <summary>
        /// The configuration applied to the selected joints.
        /// </summary>
        public TInfo Info => _info;
    }

    /// <summary>
    /// A hand-data consumer that spawns and drives something per joint: a body, a collider, or an
    /// actuator.
    /// </summary>
    /// <typeparam name="TInfo">Per-joint configuration, authored through <see cref="JointFilter{TInfo}"/>.</typeparam>
    /// <typeparam name="TState">Per-joint runtime state, carried between frames.</typeparam>
    /// <remarks>
    /// <para>
    /// Each joint is initialized once via <see cref="InitJoint"/> and then updated every frame via
    /// <see cref="ProcessJoint"/>, which is handed the state the previous call returned, seeded by
    /// <see cref="InitJoint"/>. Joints with no configuration, or no mapped <see cref="Transform"/>,
    /// are skipped.
    /// </para>
    /// </remarks>
    public class HandProcessor<TInfo, TState> : MonoBehaviour where TInfo : struct
    {
        [Header("Hand Source")]
        [SerializeField, Interface(typeof(IHand))]
        [Tooltip("The tracked hand this processor reads directly.")]
        private UnityEngine.Object _inputHand;

        protected IHand InputHand { get; private set; }

        [Header("Joint Transform Source")]
        [SerializeField, Interface(typeof(IHandJointTransforms))]
        [Tooltip("The bone transforms this processor attaches to, mapped per joint.")]
        private UnityEngine.Object _jointTransforms;

        /// <summary>
        /// The bone transforms this processor attaches to.
        /// </summary>
        protected IHandJointTransforms JointTransforms { get; private set; }

        [Header("Joint Configuration")]
        [SerializeField]
        [Tooltip("Which joints to process, and the configuration each one gets.")]
        private List<JointFilter<TInfo>> _jointInfo = new List<JointFilter<TInfo>>();

        /// <summary>
        /// Per-joint runtime state, indexed by <see cref="HandJointId"/>.
        /// </summary>
        protected TState[] _jointState;

        /// <summary>
        /// Which entries of <see cref="_jointState"/> have been through <see cref="InitJoint"/>.
        /// </summary>
        protected bool[] _jointInitialized;

        private TInfo?[] _jointInfoCache;
        private HandData _handData;
        private bool _init;
        protected bool _started = false;

        protected HandData HandData => _handData;

        protected Transform TrackingSpace => InputHand != null ? InputHand.TrackingSpace : transform;

        protected virtual JointSpace RequiredJointSpace => JointSpace.ParentSpace;

        /// <summary>
        /// Whether per-frame processing is skipped, for a subclass that only needs to set its
        /// joints up once.
        /// </summary>
        protected virtual bool SkipProcessJoints => false;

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
            this.AssertCollectionField(_jointInfo, nameof(_jointInfo));
            this.EndStart(ref _started);
        }

        protected virtual void OnEnable()
        {
            if (_started)
            {
                InputHand.WhenHandUpdated += HandleInputHandUpdated;
                HandleInputHandUpdated();
            }
        }

        protected virtual void OnDisable()
        {
            if (_started)
            {
                InputHand.WhenHandUpdated -= HandleInputHandUpdated;
                DisposeJoints();
                _init = false;
                _jointState = null;
                _jointInitialized = null;
                _jointInfoCache = null;
            }
        }

        /// <summary>
        /// The runtime state of <paramref name="jointId"/>, or <c>default</c> if that joint was
        /// never initialized.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public TState GetJointState(HandJointId jointId)
        {
            int index = (int)jointId;
            if (_jointState != null && (uint)index < (uint)_jointState.Length && _jointInitialized[index])
            {
                return _jointState[index];
            }

            return default;
        }

        protected void SetJointState(HandJointId jointId, TState jointState)
        {
            if (_jointState == null)
            {
                _jointState = new TState[(int)HandJointId.HandEnd];
                _jointInitialized = new bool[(int)HandJointId.HandEnd];
            }

            int index = (int)jointId;
            if ((uint)index < (uint)_jointState.Length)
            {
                _jointState[index] = jointState;
                _jointInitialized[index] = true;
            }
        }

        private void HandleInputHandUpdated()
        {
            if (!isActiveAndEnabled || InputHand == null || InputHand.HandData == null)
            {
                return;
            }

            if (_handData == null)
            {
                _handData = new HandData(InputHand.HandData.Handedness);
            }

            _handData.CopyFrom(InputHand.HandData);
            _handData.SetJointSpace(RequiredJointSpace);

            if (!InputHand.HasSkeleton())
            {
                return;
            }

            if (!_init)
            {
                InitJoints();
                _init = true;
            }

            if (!SkipProcessJoints)
            {
                ProcessJoints();
            }
        }

        protected virtual void InitJoints()
        {
            for (int i = (int)HandJointId.HandStart; i < (int)HandJointId.HandEnd; i++)
            {
                HandJointId jointId = (HandJointId)i;
                TInfo? jointInfo = FindJointInfo(jointId);
                if (!jointInfo.HasValue)
                {
                    continue;
                }

                Transform jointTransform = JointTransforms.GetTransform(jointId);
                if (jointTransform != null)
                {
                    SetJointState(jointId, InitJoint(jointId, jointTransform, jointInfo.Value));
                }
            }
        }

        /// <summary>
        /// Sets up a single joint. Override to create and configure whatever this processor
        /// attaches per joint.
        /// </summary>
        protected virtual TState InitJoint(HandJointId jointId, Transform jointTransform, TInfo jointInfo) => default;

        private void DisposeJoints()
        {
            if (_jointState == null || _jointInitialized == null)
            {
                return;
            }

            for (int i = (int)HandJointId.HandStart; i < (int)HandJointId.HandEnd; i++)
            {
                if (_jointInitialized[i])
                {
                    DisposeJoint((HandJointId)i, _jointState[i]);
                }
            }
        }

        /// <summary>
        /// Releases whatever <see cref="InitJoint"/> created for a joint. Override for state the
        /// processor owns outright; leave it alone for state that belongs to the bone and is
        /// re-adopted on the next init.
        /// </summary>
        /// <remarks>
        /// Called for every initialized joint before the per-joint state is dropped, so the state
        /// passed here is still the one <see cref="InitJoint"/> returned.
        /// </remarks>
        protected virtual void DisposeJoint(HandJointId jointId, TState jointState)
        {
        }

        private void ProcessJoints()
        {
            for (int i = (int)HandJointId.HandStart; i < (int)HandJointId.HandEnd; i++)
            {
                HandJointId jointId = (HandJointId)i;
                TInfo? jointInfo = FindJointInfo(jointId);
                if (!jointInfo.HasValue)
                {
                    continue;
                }

                Transform jointTransform = JointTransforms.GetTransform(jointId);
                if (jointTransform != null)
                {
                    SetJointState(jointId,
                        ProcessJoint(jointId, jointTransform, jointInfo.Value, GetJointState(jointId)));
                }
            }
        }

        /// <summary>
        /// Updates a single joint. Override to track whatever <see cref="InitJoint"/> created
        /// against the current hand pose.
        /// </summary>
        protected virtual TState ProcessJoint(HandJointId jointId, Transform jointTransform, TInfo jointInfo, TState jointState) => default;

        /// <summary>
        /// The configuration for <paramref name="jointId"/>, or null if no mask selects it.
        /// </summary>
        /// <remarks>
        /// Where two entries select the same joint, the first wins.
        /// </remarks>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        protected TInfo? FindJointInfo(HandJointId jointId)
        {
            if (_jointInfoCache == null)
            {
                _jointInfoCache = new TInfo?[(int)HandJointId.HandEnd];
                foreach (JointFilter<TInfo> info in _jointInfo)
                {
                    for (int i = (int)HandJointId.HandStart; i < (int)HandJointId.HandEnd; i++)
                    {
                        if (info.Mask.Has((HandJointId)i) && !_jointInfoCache[i].HasValue)
                        {
                            _jointInfoCache[i] = info.Info;
                        }
                    }
                }
            }

            int index = (int)jointId;
            return (uint)index < (uint)_jointInfoCache.Length ? _jointInfoCache[index] : null;
        }

        #region Inject

        public void InjectAllHandProcessor(IHand inputHand,
            IHandJointTransforms jointTransforms, List<JointFilter<TInfo>> jointInfo)
        {
            InjectInputHand(inputHand);
            InjectJointTransforms(jointTransforms);
            InjectJointInfo(jointInfo);
        }

        public void InjectInputHand(IHand inputHand)
        {
            if (_started && isActiveAndEnabled)
            {
                InputHand.WhenHandUpdated -= HandleInputHandUpdated;
            }

            _inputHand = inputHand as UnityEngine.Object;
            InputHand = inputHand;

            if (_started && isActiveAndEnabled)
            {
                InputHand.WhenHandUpdated += HandleInputHandUpdated;
                HandleInputHandUpdated();
            }
        }

        public void InjectJointTransforms(IHandJointTransforms jointTransforms)
        {
            _jointTransforms = jointTransforms as UnityEngine.Object;
            JointTransforms = jointTransforms;
        }

        public void InjectJointInfo(List<JointFilter<TInfo>> jointInfo)
        {
            _jointInfo = jointInfo;

            // FindJointInfo builds this lazily and otherwise only drops it on disable, so without
            // this the injected configuration is ignored once a lookup has already happened.
            _jointInfoCache = null;
        }

        #endregion
    }
}
