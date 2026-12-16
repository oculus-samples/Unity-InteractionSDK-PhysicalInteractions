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
using Handedness = Oculus.Interaction.Input.Handedness;

namespace Meta.XR.Interaction.Input
{
    /// <summary>
    /// Chooses the first available hand and blends to it from the currently published pose.
    /// </summary>
    public class HandBlender : MonoBehaviour, IHand, IDeltaTimeConsumer
    {
        [SerializeField, Tooltip("Which hand this is.")]
        private Handedness _handedness = Handedness.Left;

        [SerializeField, Interface(typeof(IHand))]
        [Tooltip("Hand sources in priority order. The first source with a skeleton owns the output.")]
        private List<UnityEngine.Object> _hands = new List<UnityEngine.Object>();

        private IReadOnlyList<IHand> Hands { get; set; }

        private (IHand hand, bool hasSkeleton, Action handleHandUpdated)[] _sources;

        [SerializeField, Min(0f)]
        [Tooltip("Seconds spent blending when the selected hand changes.")]
        private float _blendDuration = 0.1f;

        private IHand _targetHand;
        private Transform _trackingSpace;
        private readonly HandData _handData = new HandData();
        private HandData _blendStart;
        private HandData _targetData;
        private float _blendTime;
        private bool _isBlending;
        private bool _isDirty;
        private Func<float> _deltaTimeProvider = () => Time.deltaTime;
        protected bool _started = false;

        public Transform TrackingSpace => _trackingSpace;

        public HandData HandData => _handData;

        public IHand TargetHand => _targetHand;

        public event Action WhenHandUpdated = delegate { };

        public void SetDeltaTimeProvider(Func<float> deltaTimeProvider)
        {
            _deltaTimeProvider = deltaTimeProvider;
        }

        protected virtual void Awake()
        {
            _handData.Handedness = _handedness;
            if (Hands == null)
            {
                Hands = _hands.ConvertAll(hand => hand as IHand);
            }
        }

        protected virtual void Start()
        {
            this.BeginStart(ref _started);
            this.AssertCollectionItems(Hands, nameof(_hands));
            this.AssertIsTrue(_blendDuration >= 0f);
            this.EndStart(ref _started);
        }

        protected virtual void OnEnable()
        {
            if (_started)
            {
                Subscribe();
                Process(0f);
            }
        }

        protected virtual void OnDisable()
        {
            if (_started)
            {
                Unsubscribe();
                _targetHand = null;
                ClearOutput();
            }
        }

        protected virtual void LateUpdate()
        {
            if (_started)
            {
                Process(_deltaTimeProvider());
            }
        }

        /// <summary>
        /// Resolves priority and advances the blend. Called automatically in LateUpdate.
        /// </summary>
        public void Process(float deltaTime)
        {
            if (!_isDirty && !_isBlending)
            {
                return;
            }

            if (_isDirty)
            {
                _isDirty = false;
                IHand nextTarget = ResolveTarget();
                if (nextTarget == null)
                {
                    _targetHand = null;
                    ClearOutput();
                    return;
                }

                Transform nextSpace = nextTarget.TrackingSpace;
                if (nextSpace != _trackingSpace)
                {
                    _handData.ChangeTrackingSpace(_trackingSpace, nextSpace);
                    if (_isBlending && nextTarget == _targetHand)
                    {
                        _blendStart.ChangeTrackingSpace(_trackingSpace, nextSpace);
                    }

                    _trackingSpace = nextSpace;
                }

                if (nextTarget != _targetHand)
                {
                    BeginTransition(nextTarget);
                }

                CopyIntoOutputSpace(_targetHand, ref _targetData);
            }

            if (!this.HasSkeleton())
            {
                CopyTargetToOutput();
            }
            else if (_isBlending)
            {
                _blendTime += Mathf.Max(0f, deltaTime);
                float progress = _blendDuration == 0f ?
                    1f : Mathf.Clamp01(_blendTime / _blendDuration);
                HandData.LerpUnclamped(_blendStart, _targetData, progress, _handData);
                _isBlending = progress < 1f;
            }
            else
            {
                _handData.CopyFrom(_targetData);
            }

            WhenHandUpdated();
        }

        private IHand ResolveTarget()
        {
            for (int i = 0; i < _sources.Length; i++)
            {
                if (_sources[i].hasSkeleton)
                {
                    return _sources[i].hand;
                }
            }

            return null;
        }

        private void Subscribe()
        {
            _sources = new (IHand, bool, Action)[Hands.Count];
            for (int i = 0; i < Hands.Count; i++)
            {
                int index = i;
                IHand hand = Hands[i];
                Action handleHandUpdated = () => HandleHandUpdated(index);
                _sources[i] = (hand, hand.HasSkeleton(), handleHandUpdated);
                hand.WhenHandUpdated += handleHandUpdated;
            }

            _isDirty = true;
        }

        private void Unsubscribe()
        {
            for (int i = 0; i < _sources.Length; i++)
            {
                _sources[i].hand.WhenHandUpdated -= _sources[i].handleHandUpdated;
            }

            _sources = null;
            _isDirty = false;
        }

        private void HandleHandUpdated(int index)
        {
            _sources[index].hasSkeleton = _sources[index].hand.HasSkeleton();
            _isDirty = true;
        }

        private void BeginTransition(IHand nextTarget)
        {
            _targetHand = nextTarget;
            _blendTime = 0f;

            if (!this.HasSkeleton() || nextTarget == null || _blendDuration == 0f)
            {
                _isBlending = false;
                return;
            }

            if (_blendStart == null)
            {
                _blendStart = new HandData(_handData.Handedness);
            }

            _blendStart.CopyFrom(_handData);
            _isBlending = true;
        }

        private void CopyIntoOutputSpace(IHand source, ref HandData destination)
        {
            HandData sourceData = source.HandData;
            if (destination == null)
            {
                destination = new HandData(sourceData.Handedness);
            }

            destination.CopyFrom(sourceData);
            destination.SetJointSpace(JointSpace.ParentSpace);
        }

        private void CopyTargetToOutput()
        {
            _handData.CopyFrom(_targetData);
        }

        private void ClearOutput()
        {
            _trackingSpace = null;
            _isBlending = false;
            if (!this.HasSkeleton())
            {
                return;
            }

            for (int i = (int)HandJointId.HandStart; i < (int)HandJointId.HandEnd; i++)
            {
                HandJointId jointId = (HandJointId)i;
                _handData.SetJoint(jointId, new HandJoint(jointId));
            }

            WhenHandUpdated();
        }

        #region Inject

        public void InjectAllHandBlender(IReadOnlyList<IHand> hands, float blendDuration)
        {
            InjectHands(hands);
            InjectBlendDuration(blendDuration);
        }

        public void InjectHands(IReadOnlyList<IHand> hands)
        {
            if (_started && isActiveAndEnabled)
            {
                Unsubscribe();
            }

            Hands = hands;
            _hands = new List<IHand>(hands).ConvertAll(hand => hand as UnityEngine.Object);

            if (_started && isActiveAndEnabled)
            {
                Subscribe();
            }
        }

        public void InjectBlendDuration(float blendDuration)
        {
            _blendDuration = blendDuration;
        }

        public void InjectHandedness(Handedness handedness)
        {
            _handedness = handedness;
            _handData.Handedness = handedness;
        }

        #endregion
    }
}
