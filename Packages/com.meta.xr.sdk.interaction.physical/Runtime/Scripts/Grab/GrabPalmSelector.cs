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
using Oculus.Interaction.GrabAPI;
using Oculus.Interaction.Input;
using UnityEngine;
using IHand = Meta.XR.Interaction.Input.IHand;

namespace Meta.XR.Interaction.Grab
{
    public class GrabPalmSelector : MonoBehaviour, IFingerGrabDriver
    {
        private static readonly Vector2[] _defaultCurlRanges =
        {
            new Vector2(190f, 220f),
            new Vector2(180f, 250f),
            new Vector2(180f, 250f),
            new Vector2(180f, 250f),
            new Vector2(180f, 245f),
        };

        [SerializeField, Range(0f, 1f)]
        [Tooltip("The normalized grab strength threshold at which a finger is considered to start grabbing.")]
        private float _startThreshold = 0.9f;
        public float StartThreshold
        {
            get => _startThreshold;
            set => _startThreshold = value;
        }

        [SerializeField, Range(0f, 1f)]
        [Tooltip("The normalized grab strength threshold at which a finger is considered to release the grab.")]
        private float _releaseThreshold = 0.85f;
        public float ReleaseThreshold
        {
            get => _releaseThreshold;
            set => _releaseThreshold = value;
        }

        [Section("Curl ranges")]
        [SerializeField]
        [Tooltip("The curl angle range (min, max) used to normalize the thumb grab strength.")]
        private Vector2 _thumbRange = new Vector2(190f, 220f);
        public Vector2 ThumbRange
        {
            get => _thumbRange;
            set
            {
                _thumbRange = value;
                _detector.SetCurlRange(HandFinger.Thumb, value);
            }
        }

        [Section("Curl ranges")]
        [SerializeField]
        [Tooltip("The curl angle range (min, max) used to normalize the index finger grab strength.")]
        private Vector2 _indexRange = new Vector2(180f, 250f);
        public Vector2 IndexRange
        {
            get => _indexRange;
            set
            {
                _indexRange = value;
                _detector.SetCurlRange(HandFinger.Index, value);
            }
        }

        [Section("Curl ranges")]
        [SerializeField]
        [Tooltip("The curl angle range (min, max) used to normalize the middle finger grab strength.")]
        private Vector2 _middleRange = new Vector2(180f, 250f);
        public Vector2 MiddleRange
        {
            get => _middleRange;
            set
            {
                _middleRange = value;
                _detector.SetCurlRange(HandFinger.Middle, value);
            }
        }

        [Section("Curl ranges")]
        [SerializeField]
        [Tooltip("The curl angle range (min, max) used to normalize the ring finger grab strength.")]
        private Vector2 _ringRange = new Vector2(180f, 250f);
        public Vector2 RingRange
        {
            get => _ringRange;
            set
            {
                _ringRange = value;
                _detector.SetCurlRange(HandFinger.Ring, value);
            }
        }

        [Section("Curl ranges")]
        [SerializeField]
        [Tooltip("The curl angle range (min, max) used to normalize the pinky finger grab strength.")]
        private Vector2 _pinkyRange = new Vector2(180f, 245f);
        public Vector2 PinkyRange
        {
            get => _pinkyRange;
            set
            {
                _pinkyRange = value;
                _detector.SetCurlRange(HandFinger.Pinky, value);
            }
        }

        [Space]
        [Tooltip("The tracked hand used for palm detection.")]
        [SerializeField, Interface(typeof(IHand))]
        private UnityEngine.Object _hand;
        private IHand Hand { get; set; }

        [Tooltip("The interactor this selector drives.")]
        [SerializeField]
        private Interactor _interactor;

        [Tooltip("Optional transform updated to the computed grab point each frame.")]
        [SerializeField, Optional]
        private Transform _targetTransform;

        [Tooltip("The default palm grabbing rule used when no per-interactable override is present.")]
        [SerializeField]
        private GrabbingRule _fallbackRule = GrabbingRule.DefaultPalmRule;

        private GrabbingRule _activeRule = GrabbingRule.DefaultPalmRule;
        private readonly PalmGrabDetector _detector = new PalmGrabDetector(_defaultCurlRanges);
        private Pose _pose = Pose.identity;
        private bool _isSelected;
        protected bool _started = false;

        public event Action WhenSelected = delegate { };
        public event Action WhenUnselected = delegate { };

        protected virtual void Reset()
        {
            _targetTransform = transform;
        }

        protected virtual void Awake()
        {
            if (Hand == null)
            {
                Hand = _hand as IHand;
            }

            _detector.SetCurlRange(HandFinger.Thumb, ThumbRange);
            _detector.SetCurlRange(HandFinger.Index, IndexRange);
            _detector.SetCurlRange(HandFinger.Middle, MiddleRange);
            _detector.SetCurlRange(HandFinger.Ring, RingRange);
            _detector.SetCurlRange(HandFinger.Pinky, PinkyRange);
        }

        protected virtual void Start()
        {
            this.BeginStart(ref _started);
            this.AssertField(Hand, nameof(_hand));
            this.AssertField(_interactor, nameof(_interactor));
            this.EndStart(ref _started);
        }

        protected virtual void OnEnable()
        {
            if (_started)
            {
                _interactor.WhenPreprocessed += HandlePreprocessed;
                _interactor.WhenInteractableSet.Action += HandleInteractableSet;
                _interactor.WhenInteractableUnset.Action += HandleInteractableUnset;

                if (_interactor.HasInteractable)
                {
                    HandleInteractableSet(_interactor.Interactable);
                }
            }
        }

        protected virtual void OnDisable()
        {
            if (_started)
            {
                _interactor.WhenPreprocessed -= HandlePreprocessed;
                _interactor.WhenInteractableSet.Action -= HandleInteractableSet;
                _interactor.WhenInteractableUnset.Action -= HandleInteractableUnset;

                _activeRule = _fallbackRule;
                if (_isSelected)
                {
                    _isSelected = false;
                    WhenUnselected();
                }
            }
        }

        private void HandleInteractableSet(Interactable interactable)
        {
            _activeRule = GetRule(interactable);
        }

        private GrabbingRule GetRule(Interactable interactable) =>
            interactable.TryGetComponent(out GrabbingRuleProvider provider)
                && provider.TryGetRule(_interactor.Id, SupportedGrabTypes.Palm, out GrabbingRule rule)
                ? rule : _fallbackRule;

        private void HandleInteractableUnset(Interactable interactable)
        {
            _activeRule = _fallbackRule;
            if (_isSelected)
            {
                _isSelected = false;
                WhenUnselected();
            }
        }

        private void HandlePreprocessed()
        {
            _detector.Update(Hand?.HandData, StartThreshold, ReleaseThreshold);
            _pose = GetGrabPoint();

            if (_targetTransform != null)
            {
                _targetTransform.SetPose(_pose);
            }

            if (!_isSelected)
            {
                if (_detector.IsSelectFingersChanged(_activeRule))
                {
                    _isSelected = true;
                    WhenSelected();
                }
            }
            else if (_detector.IsUnselectFingersChanged(_activeRule))
            {
                _isSelected = false;
                WhenUnselected();
            }
        }

        private Pose GetGrabPoint()
        {
            if (!_detector.TryGetGrabPose(out Pose trackingPose))
            {
                return Pose.identity;
            }

            return Hand.TrackingSpace != null
                ? Hand.TrackingSpace.TransformPose(trackingPose)
                : trackingPose;
        }

        public Pose GetPose() => _pose;

        public bool TryComputeInteractable(Interactable interactable,
            out FingerGrabStrengthResult result, out Pose pose)
        {
            GrabbingRule grabbingRules = GetRule(interactable);
            if (grabbingRules.Equals(GrabbingRule.UnsupportedRule))
            {
                result = default;
                pose = Pose.identity;
                return false;
            }

            bool includeGrabbing = _interactor.SelectedInteractable == interactable
                || _detector.IsSelectFingersChanged(grabbingRules);
            float grabStrength = _detector.GetGraspScore(grabbingRules, includeGrabbing);
            result = new FingerGrabStrengthResult(grabStrength,
                _detector.HandGrabbingFingers());
            pose = _pose;
            return true;
        }

        #region Inject

        public void InjectAllGrabPalmSelector(IHand hand, Interactor interactor,
            GrabbingRule fallbackRule)
        {
            InjectHand(hand);
            InjectInteractor(interactor);
            InjectFallbackRule(fallbackRule);
        }

        public void InjectHand(IHand hand)
        {
            _hand = hand as UnityEngine.Object;
            Hand = hand;
        }

        public void InjectInteractor(Interactor interactor)
        {
            _interactor = interactor;
        }

        public void InjectFallbackRule(GrabbingRule fallbackRule)
        {
            _fallbackRule = fallbackRule;
        }

        #endregion
    }

    internal sealed class PalmGrabDetector : IFingerGrabState
    {
        private static readonly Vector3 _poseVolumeOffset = new Vector3(0.07f, -0.03f, 0f);

        private sealed class FingerState
        {
            private Vector2 _normalization;

            public float Strength { get; private set; }
            public bool IsGrabbing { get; private set; }
            public bool Changed { get; private set; }

            public FingerState(Vector2 range)
            {
                SetRange(range);
            }

            public void SetRange(Vector2 range)
            {
                _normalization = new Vector2(range.x, 1f / (range.y - range.x));
            }

            public void BeginUpdate()
            {
                Changed = false;
            }

            public void Update(float strength, float startThreshold, float releaseThreshold)
            {
                Strength = strength;
                if (Strength > startThreshold && !IsGrabbing)
                {
                    IsGrabbing = true;
                    Changed = true;
                }
                else if (Strength < releaseThreshold && IsGrabbing)
                {
                    IsGrabbing = false;
                    Changed = true;
                }
            }

            public void Invalidate()
            {
                Strength = 0f;
                if (IsGrabbing)
                {
                    IsGrabbing = false;
                    Changed = true;
                }
            }

            public float Normalize(float angle)
            {
                return Mathf.Clamp01((angle - _normalization.x) * _normalization.y);
            }
        }

        private static readonly HandJointId[][] _curlJoints =
        {
            new[] { HandJointId.HandThumb1, HandJointId.HandThumb2, HandJointId.HandThumb3, HandJointId.HandThumbTip },
            new[] { HandJointId.HandIndex1, HandJointId.HandIndex2, HandJointId.HandIndex3, HandJointId.HandIndexTip },
            new[] { HandJointId.HandMiddle1, HandJointId.HandMiddle2, HandJointId.HandMiddle3, HandJointId.HandMiddleTip },
            new[] { HandJointId.HandRing1, HandJointId.HandRing2, HandJointId.HandRing3, HandJointId.HandRingTip },
            new[] { HandJointId.HandPinky1, HandJointId.HandPinky2, HandJointId.HandPinky3, HandJointId.HandPinkyTip },
        };

        private readonly FingerState[] _fingers;
        private Pose _grabPose = Pose.identity;
        private bool _hasGrabPose;

        public PalmGrabDetector(Vector2[] ranges)
        {
            _fingers = new FingerState[Constants.NUM_FINGERS];
            for (int i = 0; i < _fingers.Length; i++)
            {
                _fingers[i] = new FingerState(ranges[i]);
            }
        }

        public void SetCurlRange(HandFinger finger, Vector2 range)
        {
            _fingers[(int)finger].SetRange(range);
        }

        public void Update(HandData handData, float startThreshold, float releaseThreshold)
        {
            BeginUpdate();
            if (handData == null || !TryComputeGrabPose(handData, out _grabPose))
            {
                InvalidateAll();
                return;
            }

            _hasGrabPose = true;
            for (int i = 0; i < Constants.NUM_FINGERS; i++)
            {
                HandFinger finger = (HandFinger)i;
                if (TryGetStrength(handData, finger, out float strength))
                {
                    _fingers[i].Update(strength, startThreshold, releaseThreshold);
                }
                else
                {
                    _fingers[i].Invalidate();
                }
            }
        }

        public bool TryGetGrabPose(out Pose pose)
        {
            pose = _hasGrabPose ? _grabPose : Pose.identity;
            return _hasGrabPose;
        }

        public bool GetFingerIsGrabbing(HandFinger finger) => _fingers[(int)finger].IsGrabbing;

        public bool GetFingerIsGrabbingChanged(HandFinger finger, bool targetGrabState)
        {
            FingerState state = _fingers[(int)finger];
            return state.Changed && state.IsGrabbing == targetGrabState;
        }

        public float GetFingerGrabScore(HandFinger finger) => _fingers[(int)finger].Strength;

        private void BeginUpdate()
        {
            for (int i = 0; i < _fingers.Length; i++)
            {
                _fingers[i].BeginUpdate();
            }
        }

        private void InvalidateAll()
        {
            _hasGrabPose = false;
            _grabPose = Pose.identity;
            for (int i = 0; i < _fingers.Length; i++)
            {
                _fingers[i].Invalidate();
            }
        }

        private static bool TryComputeGrabPose(HandData handData, out Pose pose)
        {
            if (!handData.TryGetJointPoseInTrackingSpace(HandJointId.HandWristRoot,
                out Pose wristPose))
            {
                pose = Pose.identity;
                return false;
            }

            Vector3 offset = handData.Handedness == Handedness.Left
                ? Constants.LeftDistal * _poseVolumeOffset.x +
                    Constants.LeftDorsal * _poseVolumeOffset.y +
                    Constants.LeftThumbSide * _poseVolumeOffset.z
                : Constants.RightDistal * _poseVolumeOffset.x +
                    Constants.RightDorsal * _poseVolumeOffset.y +
                    Constants.RightThumbSide * _poseVolumeOffset.z;
            pose = new Pose(wristPose.position + wristPose.rotation * offset, wristPose.rotation);
            return true;
        }

        private bool TryGetStrength(HandData handData, HandFinger finger, out float strength)
        {
            HandJointId[] joints = _curlJoints[(int)finger];
            if (!handData.TryGetJointPoseInTrackingSpace(joints[0], out Pose p0) ||
                !handData.TryGetJointPoseInTrackingSpace(joints[1], out Pose p1) ||
                !handData.TryGetJointPoseInTrackingSpace(joints[2], out Pose p2) ||
                !handData.TryGetJointPoseInTrackingSpace(joints[3], out Pose p3) ||
                !handData.TryGetJointPoseInTrackingSpace(HandJointId.HandWristRoot, out Pose wristPose))
            {
                strength = 0f;
                return false;
            }

            float curl = (PosesCurlValue(p0, p1, p2) +
                PosesCurlValue(p1, p2, p3)) * 0.5f;

            if (finger != HandFinger.Thumb)
            {
                Quaternion knuckleRotation = Quaternion.Inverse(wristPose.rotation) * p0.rotation;
                Vector3 fingerDirection = Vector3.ProjectOnPlane(
                    knuckleRotation * Constants.RightDorsal, Constants.RightThumbSide);
                float flexion = 180f + Vector3.SignedAngle(Constants.RightDorsal,
                    fingerDirection, Constants.RightPinkySide);
                curl = (curl * 2f + flexion) / 3f;
            }

            strength = _fingers[(int)finger].Normalize(curl);
            return true;
        }

        private static float PosesCurlValue(Pose p0, Pose p1, Pose p2)
        {
            Vector3 bone1 = p0.position - p1.position;
            Vector3 bone2 = p2.position - p1.position;
            Vector3 hinge = p1.rotation * Constants.LeftThumbSide;
            float angle = Vector3.SignedAngle(bone1, bone2, hinge);
            return angle < 0f ? angle + 360f : angle;
        }
    }
}
