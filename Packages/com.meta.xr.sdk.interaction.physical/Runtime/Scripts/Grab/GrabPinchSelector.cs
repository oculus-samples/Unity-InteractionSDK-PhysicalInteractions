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
using UnityEngine.InputSystem;
using IHand = Meta.XR.Interaction.Input.IHand;

namespace Meta.XR.Interaction.Grab
{
    public class GrabPinchSelector : MonoBehaviour, IFingerGrabDriver
    {
        [Serializable]
        public struct PinchThresholds
        {
            [Tooltip("The distance threshold at which a finger tip is considered to start pinching.")]
            public float distanceSelectStart;
            [Tooltip("The distance at which pinch hover strength starts increasing. Must be greater than distanceSelectStart.")]
            public float distanceHoverStart;
            [Tooltip("The maximum distance at which a finger tip pinch is considered to stop.")]
            public float distanceSelectStopMax;
            [Tooltip("The distance offset from the minimum pinch distance at which a finger tip pinch is considered to stop.")]
            public float distanceSelectStopOffset;
            [Tooltip("Consider the System Pinch in addition to the thresholds to decide if the finger is pinching.")]
            public bool useSystemPinch;

            public static PinchThresholds DefaultFinger => new PinchThresholds
            {
                distanceSelectStart = 0.02f,
                distanceHoverStart = 0.06f,
                distanceSelectStopMax = 0.03f,
                distanceSelectStopOffset = 0.02f,
                useSystemPinch = true,
            };

            public static PinchThresholds DefaultThumb => new PinchThresholds
            {
                distanceSelectStart = 0.03f,
                distanceHoverStart = 0.06f,
                distanceSelectStopMax = 0.05f,
                distanceSelectStopOffset = 0.04f,
                useSystemPinch = false,
            };
        }

        /// <summary>
        /// The pinch input actions for a single hand.
        /// </summary>
        [Serializable]
        public class PinchInputActions
        {
            [Tooltip("A Button action that is pressed while the index finger is pinching.")]
            public InputActionReference indexPinch;

            [Tooltip("A Button action that is pressed while the middle finger is pinching.")]
            public InputActionReference middlePinch;

            [Tooltip("A Button action that is pressed while the ring finger is pinching.")]
            public InputActionReference ringPinch;

            [Tooltip("A Button action that is pressed while the pinky finger is pinching.")]
            public InputActionReference pinkyPinch;

            /// <summary>
            /// The pinch state for <paramref name="finger"/>, or false is none is assigned
            /// </summary>
            public bool GetIsPinching(HandFinger finger)
            {
                switch (finger)
                {
                    case HandFinger.Index: return CheckIsPinching(indexPinch);
                    case HandFinger.Middle: return CheckIsPinching(middlePinch);
                    case HandFinger.Ring: return CheckIsPinching(ringPinch);
                    case HandFinger.Pinky: return CheckIsPinching(pinkyPinch);
                    default: return false;
                }
            }

            private static bool CheckIsPinching(InputActionReference reference)
            {
                return reference != null && reference.action != null && reference.action.IsPressed();
            }
        }

        [field: SerializeField]
        [field: Tooltip("The thresholds to detect if the index is pinching.")]
        public PinchThresholds IndexThresholds { get; set; } = PinchThresholds.DefaultFinger;

        [field: SerializeField]
        [field: Tooltip("The thresholds to detect if the middle is pinching.")]
        public PinchThresholds MiddleThresholds { get; set; } = PinchThresholds.DefaultFinger;

        [field: SerializeField]
        [field: Tooltip("The thresholds to detect if the ring is pinching.")]
        public PinchThresholds RingThresholds { get; set; } = PinchThresholds.DefaultFinger;

        [field: SerializeField]
        [field: Tooltip("The thresholds to detect if the pinky is pinching.")]
        public PinchThresholds PinkyThresholds { get; set; } = PinchThresholds.DefaultFinger;

        [field: SerializeField]
        [field: Tooltip("The thresholds to detect if the thumb is pinching.")]
        public PinchThresholds ThumbThresholds { get; set; } = PinchThresholds.DefaultThumb;

        [field: SerializeField]
        [field: Tooltip("The maximum dot product value allowed between the thumb and finger directions for pinch detection.")]
        public float ThumbMaxDot { get; set; } = 0.5f;

        [Space]
        [Tooltip("The tracked hand used for pinch detection.")]
        [SerializeField, Interface(typeof(IHand))]
        private UnityEngine.Object _hand;
        private IHand Hand { get; set; }

        [Tooltip("Optional actions used to force non-thumb system pinches.")]
        [SerializeField, Optional]
        private PinchInputActions _pinchInputActions = new PinchInputActions();

        [Tooltip("The interactor this selector drives.")]
        [SerializeField]
        private Interactor _interactor;

        [Tooltip("Optional transform updated to the computed grab point each frame.")]
        [SerializeField, Optional]
        private Transform _targetTransform;

        [Tooltip("The default pinch grabbing rule used when no per-interactable override is present.")]
        [SerializeField]
        private GrabbingRule _fallbackRule = GrabbingRule.DefaultPinchRule;

        private GrabbingRule _activeRule = GrabbingRule.DefaultPinchRule;
        private readonly PinchGrabDetector _detector = new PinchGrabDetector();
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
                && provider.TryGetRule(_interactor.Id, SupportedGrabTypes.Pinch, out GrabbingRule rule)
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
            _detector.Update(Hand?.HandData, ThumbThresholds, IndexThresholds,
                MiddleThresholds, RingThresholds, PinkyThresholds, ThumbMaxDot,
                _pinchInputActions);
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

        public void InjectAllGrabPinchSelector(IHand hand, Interactor interactor,
            GrabbingRule fallbackRule)
        {
            InjectAllGrabPinchSelector(hand, interactor, fallbackRule, null);
        }

        public void InjectAllGrabPinchSelector(IHand hand, Interactor interactor,
            GrabbingRule fallbackRule, PinchInputActions pinchInputActions)
        {
            InjectHand(hand);
            InjectInteractor(interactor);
            InjectFallbackRule(fallbackRule);
            InjectPinchInputActions(pinchInputActions);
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

        public void InjectPinchInputActions(PinchInputActions pinchInputActions)
        {
            _pinchInputActions = pinchInputActions;
        }

        #endregion
    }

    internal sealed class PinchGrabDetector : IFingerGrabState
    {
        private sealed class FingerState
        {
            private float _minimumDistance = float.MaxValue;

            public Vector3 TipPosition { get; private set; }
            public bool HasTipPosition { get; private set; }
            public bool IsPinching { get; private set; }
            public bool Changed { get; private set; }
            public float Strength { get; private set; }

            public void BeginUpdate()
            {
                Changed = false;
                HasTipPosition = false;
            }

            public void SetTipPosition(Vector3 position)
            {
                TipPosition = position;
                HasTipPosition = true;
            }

            public void Update(float distance, float start, float hoverStart, float stopOffset,
                float stopMax, bool forcePinch)
            {
                if (!IsPinching)
                {
                    if (forcePinch || distance < start)
                    {
                        IsPinching = true;
                        Changed = true;
                        _minimumDistance = distance;
                    }
                }
                else
                {
                    _minimumDistance = Mathf.Min(_minimumDistance, distance);
                    if (!forcePinch &&
                        (distance > stopMax || distance > _minimumDistance + stopOffset))
                    {
                        IsPinching = false;
                        Changed = true;
                        _minimumDistance = float.MaxValue;
                    }
                }

                float pinchPercent = (distance - start) / Mathf.Max(hoverStart - start, Mathf.Epsilon);
                Strength = 1f - Mathf.Clamp01(pinchPercent);
            }

            public void Invalidate()
            {
                HasTipPosition = false;
                Strength = 0f;
                _minimumDistance = float.MaxValue;
                if (IsPinching)
                {
                    IsPinching = false;
                    Changed = true;
                }
            }
        }

        private static readonly HandJointId[] _thumbJointsSelect =
        {
            HandJointId.HandThumb3,
            HandJointId.HandThumbTip,
        };

        private static readonly HandJointId[] _thumbJointsMaintain =
        {
            HandJointId.HandThumb2,
            HandJointId.HandThumb3,
            HandJointId.HandThumbTip,
        };

        private static readonly HandJointId[] _indexJoints =
        {
            HandJointId.HandIndex1,
            HandJointId.HandIndex2,
            HandJointId.HandIndex3,
            HandJointId.HandIndexTip,
        };

        private readonly FingerState[] _fingers =
        {
            new FingerState(),
            new FingerState(),
            new FingerState(),
            new FingerState(),
            new FingerState(),
        };
        private readonly Pose[] _indexPoses = new Pose[_indexJoints.Length];
        private readonly Pose[] _thumbSelectPoses = new Pose[_thumbJointsSelect.Length];
        private readonly Pose[] _thumbMaintainPoses = new Pose[_thumbJointsMaintain.Length];

        private Pose _wristPose = Pose.identity;
        private bool _hasWristPose;

        public void Update(HandData handData,
            GrabPinchSelector.PinchThresholds thumbThresholds,
            GrabPinchSelector.PinchThresholds indexThresholds,
            GrabPinchSelector.PinchThresholds middleThresholds,
            GrabPinchSelector.PinchThresholds ringThresholds,
            GrabPinchSelector.PinchThresholds pinkyThresholds,
            float thumbMaxDot, GrabPinchSelector.PinchInputActions pinchInputActions)
        {
            BeginUpdate();
            if (handData == null)
            {
                InvalidateAll();
                return;
            }

            _hasWristPose = handData.TryGetJointPoseInTrackingSpace(
                HandJointId.HandWristRoot, out _wristPose);
            if (!_hasWristPose)
            {
                InvalidateAll();
                return;
            }

            UpdateThumb(handData, thumbThresholds, thumbMaxDot);
            UpdateFinger(handData, HandFinger.Index, indexThresholds, pinchInputActions);
            UpdateFinger(handData, HandFinger.Middle, middleThresholds, pinchInputActions);
            UpdateFinger(handData, HandFinger.Ring, ringThresholds, pinchInputActions);
            UpdateFinger(handData, HandFinger.Pinky, pinkyThresholds, pinchInputActions);
        }

        public bool TryGetGrabPose(out Pose pose)
        {
            FingerState thumb = _fingers[(int)HandFinger.Thumb];
            if (!_hasWristPose || !thumb.HasTipPosition)
            {
                pose = Pose.identity;
                return false;
            }

            Vector3 center = thumb.TipPosition;
            float strongest = float.NegativeInfinity;
            for (int i = (int)HandFinger.Index; i < Constants.NUM_FINGERS; i++)
            {
                FingerState finger = _fingers[i];
                if (finger.HasTipPosition && finger.Strength > strongest)
                {
                    strongest = finger.Strength;
                    center = Vector3.Lerp(thumb.TipPosition, finger.TipPosition, 0.33f);
                }
            }

            pose = new Pose(center, _wristPose.rotation);
            return true;
        }

        public bool GetFingerIsGrabbing(HandFinger finger) => _fingers[(int)finger].IsPinching;

        public bool GetFingerIsGrabbingChanged(HandFinger finger, bool targetGrabState)
        {
            FingerState state = _fingers[(int)finger];
            return state.Changed && state.IsPinching == targetGrabState;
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
            _hasWristPose = false;
            _wristPose = Pose.identity;
            for (int i = 0; i < _fingers.Length; i++)
            {
                _fingers[i].Invalidate();
            }
        }

        private void UpdateThumb(HandData handData,
            GrabPinchSelector.PinchThresholds thresholds, float maximumDotAllowed)
        {
            FingerState thumb = _fingers[(int)HandFinger.Thumb];
            if (!TryGetPose(handData, HandJointId.HandThumbTip, out Pose thumbTip) ||
                !TryGetPose(handData, HandJointId.HandThumb3, out Pose thumbStart) ||
                !TryGetPose(handData, HandJointId.HandIndex2, out Pose indexPose) ||
                !TryGetPoses(handData, _indexJoints, _indexPoses))
            {
                thumb.Invalidate();
                return;
            }

            thumb.SetTipPosition(thumbTip.position);
            float distance = float.PositiveInfinity;
            Vector3 indexSideDirection = indexPose.rotation *
                (handData.Handedness == Handedness.Left
                    ? Constants.LeftThumbSide
                    : Constants.RightThumbSide);
            Plane indexPlane = new Plane(indexSideDirection, indexPose.position);
            float distanceToPlane = Mathf.Abs(indexPlane.GetDistanceToPoint(thumbTip.position));
            if (distanceToPlane > 0f &&
                distanceToPlane < Mathf.Max(thresholds.distanceHoverStart, thresholds.distanceSelectStopMax))
            {
                distance = GetClosestDistanceToJoints(thumbStart.position,
                    thumbTip.position, _indexPoses, maximumDotAllowed);
            }

            thumb.Update(distance, thresholds.distanceSelectStart, thresholds.distanceHoverStart,
                thresholds.distanceSelectStopOffset, thresholds.distanceSelectStopMax, false);
        }

        private void UpdateFinger(HandData handData, HandFinger finger,
            GrabPinchSelector.PinchThresholds thresholds,
            GrabPinchSelector.PinchInputActions pinchInputActions)
        {
            FingerState state = _fingers[(int)finger];
            if (!TryGetPose(handData, HandJointUtils.GetHandFingerTip(finger), out Pose tipPose))
            {
                state.Invalidate();
                return;
            }

            state.SetTipPosition(tipPose.position);
            float distance = float.PositiveInfinity;
            if (state.IsPinching)
            {
                if (!TryGetPoses(handData, _thumbJointsMaintain, _thumbMaintainPoses))
                {
                    state.Invalidate();
                    return;
                }
                distance = GetClosestDistanceToJoints(tipPose.position, _thumbMaintainPoses);
            }

            if (!TryGetPoses(handData, _thumbJointsSelect, _thumbSelectPoses))
            {
                state.Invalidate();
                return;
            }
            if (IsPointNearThumb(tipPose.position, _thumbSelectPoses))
            {
                distance = GetClosestDistanceToJoints(tipPose.position, _thumbSelectPoses);
            }

            bool systemPinch = thresholds.useSystemPinch &&
                IsSystemPinching(pinchInputActions, finger);
            state.Update(distance, thresholds.distanceSelectStart, thresholds.distanceHoverStart,
                thresholds.distanceSelectStopOffset, thresholds.distanceSelectStopMax, systemPinch);
        }

        private static bool IsSystemPinching(GrabPinchSelector.PinchInputActions pinchInputActions,
            HandFinger finger)
        {
            if (pinchInputActions == null)
            {
                return false;
            }

            return pinchInputActions.GetIsPinching(finger);
        }

        private static bool TryGetPose(HandData handData, HandJointId id, out Pose pose)
        {
            return handData.TryGetJointPoseInTrackingSpace(id, out pose);
        }

        private static bool TryGetPoses(HandData handData, HandJointId[] ids,
            Pose[] poses)
        {
            for (int i = 0; i < ids.Length; i++)
            {
                if (!TryGetPose(handData, ids[i], out poses[i]))
                {
                    return false;
                }
            }
            return true;
        }

        private static bool IsPointNearThumb(Vector3 position, Pose[] thumbPoses)
        {
            Vector3 line = thumbPoses[1].position - thumbPoses[0].position;
            Vector3 projected = Vector3.Project(position - thumbPoses[0].position,
                line.normalized);
            return Vector3.Dot(projected, line) > 0f;
        }

        private static float GetClosestDistanceToJoints(Vector3 edgeStart, Vector3 edgeEnd,
            Pose[] targetPoses, float maximumDotAllowed)
        {
            float minimumDistance = float.PositiveInfinity;
            for (int i = 0; i < targetPoses.Length - 1; i++)
            {
                Vector3 targetStart = targetPoses[i].position;
                Vector3 targetEnd = targetPoses[i + 1].position;
                if (maximumDotAllowed < 1f &&
                    Vector3.Dot((edgeEnd - edgeStart).normalized,
                        (targetEnd - targetStart).normalized) >= maximumDotAllowed)
                {
                    continue;
                }

                minimumDistance = Mathf.Min(minimumDistance,
                    DistanceSegmentToSegment(edgeStart, edgeEnd, targetStart, targetEnd));
            }
            return minimumDistance;
        }

        private static float GetClosestDistanceToJoints(Vector3 position, Pose[] targetPoses)
        {
            float minimumDistance = float.PositiveInfinity;
            for (int i = 0; i < targetPoses.Length - 1; i++)
            {
                minimumDistance = Mathf.Min(minimumDistance,
                    DistancePointToSegment(position, targetPoses[i].position,
                        targetPoses[i + 1].position));
            }
            return minimumDistance;
        }

        private static float DistancePointToSegment(Vector3 point, Vector3 start, Vector3 end)
        {
            Vector3 line = end - start;
            float denominator = Vector3.Dot(line, line);
            if (denominator <= Mathf.Epsilon)
            {
                return Vector3.Distance(point, start);
            }

            float projection = Vector3.Dot(point - start, line) / denominator;
            return Vector3.Distance(point, start + Mathf.Clamp01(projection) * line);
        }

        private static float DistanceSegmentToSegment(Vector3 a0, Vector3 a1,
            Vector3 b0, Vector3 b1)
        {
            Vector3 aDirection = a1 - a0;
            Vector3 bDirection = b1 - b0;
            Vector3 betweenStarts = a0 - b0;
            float aLengthSquared = Vector3.Dot(aDirection, aDirection);
            float bLengthSquared = Vector3.Dot(bDirection, bDirection);
            float directionDot = Vector3.Dot(aDirection, bDirection);
            float aStartDot = Vector3.Dot(aDirection, betweenStarts);
            float bStartDot = Vector3.Dot(bDirection, betweenStarts);
            float denominator = aLengthSquared * bLengthSquared - directionDot * directionDot;

            float aParameter = denominator > Mathf.Epsilon
                ? Mathf.Clamp01((directionDot * bStartDot - aStartDot * bLengthSquared) /
                    denominator)
                : 0f;
            float bParameter = bLengthSquared > Mathf.Epsilon
                ? (directionDot * aParameter + bStartDot) / bLengthSquared
                : 0f;

            if (bParameter < 0f)
            {
                bParameter = 0f;
                aParameter = aLengthSquared > Mathf.Epsilon
                    ? Mathf.Clamp01(-aStartDot / aLengthSquared)
                    : 0f;
            }
            else if (bParameter > 1f)
            {
                bParameter = 1f;
                aParameter = aLengthSquared > Mathf.Epsilon
                    ? Mathf.Clamp01((directionDot - aStartDot) / aLengthSquared)
                    : 0f;
            }

            Vector3 closestA = a0 + aParameter * aDirection;
            Vector3 closestB = b0 + bParameter * bDirection;
            return Vector3.Distance(closestA, closestB);
        }
    }
}
