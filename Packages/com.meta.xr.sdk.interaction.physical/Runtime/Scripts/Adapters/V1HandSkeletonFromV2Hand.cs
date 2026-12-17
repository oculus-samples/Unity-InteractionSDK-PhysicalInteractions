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
using Meta.XR.Interaction.Input;
using Oculus.Interaction;
using Oculus.Interaction.Input;
using UnityEngine;
using HandJointId = Oculus.Interaction.Input.HandJointId;
using Handedness = Oculus.Interaction.Input.Handedness;
using HandFinger = Oculus.Interaction.Input.HandFinger;
using IHandV1 = Oculus.Interaction.Input.IHand;
using IHand = Meta.XR.Interaction.Input.IHand;

namespace Meta.XR.Interaction.Adapters
{
    /// <summary>
    /// Presents a V2 hand skeleton through the V1 hand contract.
    /// </summary>
    /// <remarks>
    /// This adapter provides skeleton compatibility. Values that are not
    /// provided by the V2 skeleton are returned with conservative defaults.
    /// </remarks>
    public class V1HandSkeletonFromV2Hand : MonoBehaviour, IHandV1
    {
        [SerializeField, Interface(typeof(IHand))]
        [Tooltip("The V2 hand skeleton exposed through the V1 hand contract.")]
        private UnityEngine.Object _hand;
        private IHand Hand;

        private int _currentDataVersion;
        private int _cachedDataVersion = -1;
        private bool _cachedJointsValid;
        private Pose[] _localPoses;
        private Pose[] _wristPoses;
        private ReadOnlyHandJointPoses _localJointPoses;
        private ReadOnlyHandJointPoses _jointPosesFromWrist;
        protected bool _started = false;

        public Handedness Handedness => Hand?.HandData?.Handedness ?? Handedness.Left;
        public bool IsConnected => IsTrackedDataValid;
        public bool IsHighConfidence => IsTrackedDataValid;
        public bool IsDominantHand => false;
        public float Scale => 1f;
        public bool IsPointerPoseValid => false;
        public bool IsTrackedDataValid => Hand != null && Hand.HasSkeleton();
        public int CurrentDataVersion => _currentDataVersion;

        public event Action WhenHandUpdated = delegate { };

        protected virtual void Awake()
        {
            if (Hand == null)
            {
                Hand = _hand as IHand;
            }
        }

        protected virtual void Start()
        {
            this.BeginStart(ref _started);
            this.AssertField(Hand, nameof(_hand));
            this.EndStart(ref _started);
        }

        protected virtual void OnEnable()
        {
            if (_started)
            {
                Hand.WhenHandUpdated += HandleHandUpdated;
                HandleHandUpdated();
            }
        }

        protected virtual void OnDisable()
        {
            if (_started)
            {
                Hand.WhenHandUpdated -= HandleHandUpdated;
            }
        }

        private void HandleHandUpdated()
        {
            _currentDataVersion++;
            WhenHandUpdated();
        }

        public bool GetFingerIsPinching(HandFinger finger) => false;
        public bool GetIndexFingerIsPinching() => false;

        public bool GetPointerPose(out Pose pose)
        {
            pose = Pose.identity;
            return false;
        }

        public bool GetJointPose(HandJointId handJointId, out Pose pose)
        {
            if (!TryGetJointPoseInTrackingSpace(handJointId, out pose))
            {
                return false;
            }

            if (Hand.TrackingSpace != null)
            {
                pose = Hand.TrackingSpace.TransformPose(pose);
            }

            return true;
        }

        public bool GetJointPoseLocal(HandJointId handJointId, out Pose pose)
            => TryGetJointPoseInTrackingSpace(handJointId, out pose);

        public bool GetJointPosesLocal(out ReadOnlyHandJointPoses localJointPoses)
        {
            bool valid = TryUpdateJointPoses();
            localJointPoses = valid ? _localJointPoses : ReadOnlyHandJointPoses.Empty;
            return valid;
        }

        public bool GetJointPoseFromWrist(HandJointId handJointId, out Pose pose)
        {
            pose = Pose.identity;
            if (!TryGetJointPoseInTrackingSpace(handJointId, out Pose jointPose) ||
                !TryGetJointPoseInTrackingSpace(HandJointId.HandWristRoot, out Pose wristPose))
            {
                return false;
            }

            pose = PoseUtils.Delta(in wristPose, in jointPose);
            return true;
        }

        public bool GetJointPosesFromWrist(out ReadOnlyHandJointPoses jointPosesFromWrist)
        {
            bool valid = TryUpdateJointPoses();
            jointPosesFromWrist = valid ? _jointPosesFromWrist : ReadOnlyHandJointPoses.Empty;
            return valid;
        }

        public bool GetPalmPoseLocal(out Pose pose)
            => GetJointPoseLocal(HandJointId.HandPalm, out pose);

        public bool GetFingerIsHighConfidence(HandFinger finger) => IsTrackedDataValid;
        public float GetFingerPinchStrength(HandFinger finger) => 0f;

        public bool GetRootPose(out Pose pose)
            => GetJointPose(HandJointId.HandWristRoot, out pose);

        private bool TryGetJointPoseInTrackingSpace(HandJointId id, out Pose pose)
        {
            pose = Pose.identity;
            return IsTrackedDataValid && Hand.TryGetJointPoseInTrackingSpace(id, out pose);
        }

        private bool TryUpdateJointPoses()
        {
            if (_cachedDataVersion == _currentDataVersion)
            {
                return _cachedJointsValid;
            }

            _cachedDataVersion = _currentDataVersion;
            _cachedJointsValid = false;
            if (!IsTrackedDataValid)
            {
                return false;
            }

            _localPoses ??= new Pose[(int)HandJointId.HandEnd];
            _wristPoses ??= new Pose[(int)HandJointId.HandEnd];
            for (int i = (int)HandJointId.HandStart; i < (int)HandJointId.HandEnd; i++)
            {
                if (!Hand.TryGetJointPoseInTrackingSpace((HandJointId)i, out _localPoses[i]))
                {
                    return false;
                }
            }

            Pose wristPose = _localPoses[(int)HandJointId.HandWristRoot];
            for (int i = (int)HandJointId.HandStart; i < (int)HandJointId.HandEnd; i++)
            {
                _wristPoses[i] = PoseUtils.Delta(in wristPose, in _localPoses[i]);
            }

            _localJointPoses ??= new ReadOnlyHandJointPoses(_localPoses);
            _jointPosesFromWrist ??= new ReadOnlyHandJointPoses(_wristPoses);
            _cachedJointsValid = true;
            return true;
        }

        #region Inject

        public void InjectAllV1HandSkeletonFromV2Hand(IHand hand)
        {
            InjectHand(hand);
        }

        public void InjectHand(IHand hand)
        {
            _hand = hand as UnityEngine.Object;
            Hand = hand;
            _cachedDataVersion = -1;
        }

        #endregion Inject
    }
}
