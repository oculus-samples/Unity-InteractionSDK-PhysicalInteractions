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
using Oculus.Interaction.HandGrab;
using Oculus.Interaction.Input;
using UnityEngine;
using HandJoint = Meta.XR.Interaction.Input.HandJoint;
using IHand = Meta.XR.Interaction.Input.IHand;

namespace Meta.XR.Interaction.Grab
{
    /// <summary>
    /// A hand that passes a source hand through and, while a grab interactor
    /// hovers or selects, blends its fingers and wrist toward the grab pose
    /// according to the active <see cref="HandGrabVisualAlignmentType"/>.
    /// </summary>
    public class HandGrabVisual : IHand, IDisposable
    {
        private readonly Interactor _interactor;
        private readonly IHand _source;
        private readonly InteractableResultDelegate<HandGrabPoseResult> _handGrabPoseResultComputer;
        private readonly HandGrabVisualAlignmentType _defaultHandAlignType;
        private readonly bool _useInteractableOverrides;

        private readonly InteractableResultDelegate<FingerGrabStrengthResult> _fingerPoseResultComputer;

        private readonly InteractorActiveScope _activeScope;

        private HandData _handData;
        private HandData _targetHandData;
        private HandGrabPoseResult _handGrabPoseResult;
        private const float SpreadAllowance = 5f;
        private const float FlexionLimitToleranceDegrees = 0.001f;
        private const float MinFlexionTwistMagnitudeSquared = 1e-10f;
        private const float MinAlignedDistance = 0.02f;
        private const float MinAlignedAngle = 2.5f;

        private bool _alignmentReached = false;
        private HandGrabVisualAlignmentType _activeHandAlignType;


        public Transform TrackingSpace => _source.TrackingSpace;
        public HandData HandData => _handData;
        public event Action WhenHandUpdated = delegate { };

        /// <summary>
        /// Creates the visual hand.
        /// </summary>
        /// <param name="interactor">The interactor whose state drives the visuals.</param>
        /// <param name="source">The tracked hand passed through and blended toward the grab pose.</param>
        /// <param name="handGrabPoseResultComputer">Supplies target joints and finger freedom for the current interactable.</param>
        /// <param name="fingerPoseResultComputer">Result computer that supplies finger grab strength per candidate.</param>
        /// <param name="defaultHandAlignType">Alignment behavior used when an interactable has no per-interactable override.</param>
        /// <param name="useInteractableOverrides">Set to false to always use this visual's default alignment,
        /// ignoring <see cref="HandGrabVisualAlignmentProvider"/> on the interactable.</param>
        public HandGrabVisual(Interactor interactor, IHand source, HandGrabVisualAlignmentType defaultHandAlignType,
            InteractableResultDelegate<HandGrabPoseResult> handGrabPoseResultComputer,
            InteractableResultDelegate<FingerGrabStrengthResult> fingerPoseResultComputer,
            bool useInteractableOverrides = true)
        {
            _interactor = interactor;
            _source = source;
            _handGrabPoseResultComputer = handGrabPoseResultComputer;
            _defaultHandAlignType = defaultHandAlignType;
            _useInteractableOverrides = useInteractableOverrides;
            _handData = new HandData();
            _fingerPoseResultComputer = fingerPoseResultComputer;

            _activeScope = new InteractorActiveScope(_interactor, Register, Unregister);
        }

        private void Register()
        {
            _interactor.WhenInteractableSet.Action += HandleInteractableSet;
            _interactor.WhenInteractableUnset.Action += HandleInteractableUnset;
            _interactor.WhenInteractableSelected.Action += HandleInteractableSelected;
            _interactor.WhenInteractableUnselected.Action += HandleInteractableUnselected;
        }

        private void Unregister()
        {
            _interactor.WhenInteractableSet.Action -= HandleInteractableSet;
            _interactor.WhenInteractableUnset.Action -= HandleInteractableUnset;
            _interactor.WhenInteractableSelected.Action -= HandleInteractableSelected;
            _interactor.WhenInteractableUnselected.Action -= HandleInteractableUnselected;
            _interactor.WhenPostprocessed -= HandlePostprocessed;
            ClearActivePose();
        }

        public void Dispose()
        {
            _activeScope.Dispose();
        }

        private void HandleInteractableSet(Interactable interactable)
        {
            _activeHandAlignType = _useInteractableOverrides
                && interactable.TryGetComponent(out HandGrabVisualAlignmentProvider provider)
                && provider.TryGetAlignment(_interactor.Id, out var alignType)
                ? alignType : _defaultHandAlignType;

            if (_activeHandAlignType != HandGrabVisualAlignmentType.None)
            {
                _interactor.WhenPostprocessed += HandlePostprocessed;
            }
        }

        private void HandleInteractableUnset(Interactable interactable)
        {
            if (_activeHandAlignType != HandGrabVisualAlignmentType.None)
            {
                _interactor.WhenPostprocessed -= HandlePostprocessed;
                ClearActivePose();
            }
        }

        private void HandleInteractableSelected(Interactable interactable)
        {
            _alignmentReached = false;
            if (_activeHandAlignType != HandGrabVisualAlignmentType.None)
            {
                _handGrabPoseResultComputer(interactable, out _handGrabPoseResult, out _);
            }
        }

        private void HandleInteractableUnselected(Interactable interactable)
        {
            _alignmentReached = false;
        }

        private void HandlePostprocessed()
        {
            if (!_interactor.HasInteractable)
            {
                return;
            }

            Interactable interactable = _interactor.Interactable;
            if (_interactor.State == InteractorState.Hover)
            {
                _handGrabPoseResultComputer(interactable, out _handGrabPoseResult, out _);
            }

            _fingerPoseResultComputer(interactable, out FingerGrabStrengthResult fingerResult, out _);
            UpdateActivePose(fingerResult.GrabStrength, fingerResult.GrabbingFingers);
        }

        private void ClearActivePose()
        {
            _handGrabPoseResult = default;
            _alignmentReached = false;
            if (this.HasSkeleton())
            {
                this.ClearSkeleton();

                WhenHandUpdated.Invoke();
            }
        }

        private void UpdateActivePose(float grabStrength, HandFingerFlags grabbingFingers)
        {
            bool selecting = _interactor.HasSelectedInteractable;
            _alignmentReached = selecting && (_alignmentReached || IsAligned());

            float fingers = _alignmentReached ? 1f : grabStrength;
            (float rootStrength, float fingersStrength) = _activeHandAlignType switch
            {
                HandGrabVisualAlignmentType.AlignHandOnHover => (1f, 1f),
                HandGrabVisualAlignmentType.AlignFingersDuringHover => (selecting ? 1f : 0f, fingers),
                HandGrabVisualAlignmentType.AlignHandDuringHover => (selecting ? 1f : grabStrength, fingers),
                HandGrabVisualAlignmentType.AlignHandOnSelect when selecting => (1f, fingers),
                HandGrabVisualAlignmentType.AlignHandOnReach when _alignmentReached => (1f, 1f),
                _ => (0f, 0f),
            };

            if (fingersStrength > 0f || rootStrength > 0f)
            {
                _handData.CopyFrom(_source.HandData);
                JointSpace sourceSpace = _handData.JointSpace;
                _handData.SetJointSpace(JointSpace.ParentSpace);
                ApplyFingers(_handGrabPoseResult, fingersStrength, grabbingFingers);
                ApplyRoot(rootStrength);
                _handData.SetJointSpace(sourceSpace);
                WhenHandUpdated.Invoke();
            }
            else if (this.HasSkeleton())
            {
                this.ClearSkeleton();
                WhenHandUpdated.Invoke();
            }
        }

        private void ApplyFingers(in HandGrabPoseResult result, float strength, HandFingerFlags grabbingFingers)
        {
            if (strength <= 0f || result.Computer == null)
            {
                return;
            }

            _targetHandData ??= new HandData(_source.HandData.Handedness);
            if (!result.TryCopyHandData(_source, _targetHandData))
            {
                return;
            }

            for (int fingerIndex = 0; fingerIndex < Constants.NUM_FINGERS; fingerIndex++)
            {
                JointFreedom freedom = result.FingersFreedom[fingerIndex];
                if (freedom == JointFreedom.Free)
                {
                    continue;
                }
                if (freedom == JointFreedom.Constrained
                    && ((int)grabbingFingers & (1 << fingerIndex)) != 0)
                {
                    freedom = JointFreedom.Locked;
                }

                float openingAllowance = 0f;
                int[] jointIndices = FingersMetadata.FINGER_TO_JOINT_INDEX[fingerIndex];
                foreach (int jointIndex in jointIndices)
                {
                    HandJointId id = FingersMetadata.HAND_JOINT_IDS[jointIndex];
                    bool canSpread = FingersMetadata.HAND_JOINT_CAN_SPREAD[jointIndex];
                    if (canSpread)
                    {
                        openingAllowance = 0f;
                    }
                    if (IsFixedMetacarpal(id))
                    {
                        continue;
                    }

                    ref readonly HandJoint targetJoint = ref _targetHandData.GetJointAsReadonlyReference(id);
                    HandJoint joint = _handData.GetJoint(id);
                    if (!targetJoint.HasPose || !joint.HasPose)
                    {
                        continue;
                    }

                    Quaternion targetRotation = targetJoint.Pose.Value.rotation;
                    if (IsFixedMetacarpal(id - 1))
                    {
                        ref readonly HandJoint metacarpal = ref _handData.GetJointAsReadonlyReference(id - 1);
                        ref readonly HandJoint targetMetacarpal = ref _targetHandData.GetJointAsReadonlyReference(id - 1);
                        if (!metacarpal.HasPose || !targetMetacarpal.HasPose)
                        {
                            continue;
                        }
                        // Keep the source metacarpal while matching the target proximal in wrist space.
                        targetRotation = Quaternion.Inverse(metacarpal.Pose.Value.rotation)
                            * targetMetacarpal.Pose.Value.rotation * targetRotation;
                    }

                    Pose pose = joint.Pose.Value;
                    if (freedom == JointFreedom.Locked)
                    {
                        pose.rotation = Quaternion.Slerp(pose.rotation, targetRotation, strength);
                    }
                    else if (freedom == JointFreedom.Constrained)
                    {
                        if (!TryGetFlexionDegrees(pose.rotation, out float flexionDegrees)
                            || !TryGetFlexionDegrees(targetRotation, out float targetFlexionDegrees))
                        {
                            continue;
                        }

                        float allowanceDegrees = 90f * openingAllowance;
                        // Only the individual poses are normalized; the allowance and margin must not wrap.
                        float openingMarginDegrees = targetFlexionDegrees + allowanceDegrees - flexionDegrees;
                        float openingResponse = Mathf.Sin(Mathf.Clamp(openingMarginDegrees, 0f, 90f) * Mathf.Deg2Rad);
                        openingAllowance = Mathf.Max(openingAllowance, openingResponse);
                        Quaternion maxRotation = targetRotation
                            * Quaternion.AngleAxis(allowanceDegrees, Constants.RightPinkySide);
                        if (openingMarginDegrees < -FlexionLimitToleranceDegrees)
                        {
                            pose.rotation = Quaternion.Slerp(pose.rotation, maxRotation, strength);
                        }
                        else if (canSpread)
                        {
                            float spreadAngle = Vector3.SignedAngle(
                                pose.rotation * Constants.RightThumbSide,
                                maxRotation * Constants.RightThumbSide,
                                pose.rotation * Constants.RightDorsal);
                            float spreadFactor = 1f - Mathf.Clamp01(openingResponse * SpreadAllowance);
                            Quaternion limitedRotation = pose.rotation
                                * Quaternion.Euler(Constants.RightDorsal * spreadAngle * spreadFactor);
                            pose.rotation = Quaternion.Slerp(pose.rotation, limitedRotation, strength);
                        }
                    }
                    joint.SetPose(pose);
                    _handData.SetJoint(id, joint);
                }
            }
        }

        private static bool TryGetFlexionDegrees(in Quaternion rotation, out float flexionDegrees)
        {
            float twist = Vector3.Dot(new Vector3(rotation.x, rotation.y, rotation.z), Constants.RightPinkySide);
            // A half-turn swing perpendicular to the flexion axis has no defined twist.
            if (twist * twist + rotation.w * rotation.w <= MinFlexionTwistMagnitudeSquared)
            {
                flexionDegrees = 0f;
                return false;
            }

            // Canonicalize antipodes before atan2, including the exact half-turn convention.
            float scalar = rotation.w;
            if (scalar < 0f || (scalar == 0f && twist < 0f))
            {
                twist = -twist;
                scalar = -scalar;
            }
            flexionDegrees = 2f * Mathf.Atan2(twist, scalar) * Mathf.Rad2Deg;
            if (flexionDegrees <= -180f)
            {
                flexionDegrees = 180f;
            }
            return true;
        }

        private static bool IsFixedMetacarpal(HandJointId id)
        {
            return id == HandJointId.HandIndex0
                || id == HandJointId.HandMiddle0
                || id == HandJointId.HandRing0;
        }

        private void ApplyRoot(float strength)
        {
            if (strength <= 0f || !TryGetDesiredRootPose(out Pose desiredRoot))
            {
                return;
            }

            HandJoint wrist = _handData.GetJoint(HandJointId.HandWristRoot);
            Pose desired = TrackingSpace != null ? TrackingSpace.InverseTransformPose(desiredRoot) : desiredRoot;
            Pose pose = wrist.Pose.Value;
            PoseUtils.Lerp(ref pose, desired, strength);
            wrist.SetPose(pose);
            _handData.SetJoint(HandJointId.HandWristRoot, wrist);
        }

        private bool TryGetDesiredRootPose(out Pose desiredRoot)
        {
            if (!_source.TryGetRootPose(out Pose root))
            {
                desiredRoot = Pose.identity;
                return false;
            }

            Pose inputDelta = PoseUtils.Delta(_interactor.PointerOriginPose, root);
            desiredRoot = PoseUtils.Multiply(_interactor.PointerTargetPose, inputDelta);
            return true;
        }

        private bool IsAligned()
        {
            return TryGetDesiredRootPose(out Pose desiredRoot)
                && _source.TryGetRootPose(out Pose currentRoot)
                && AreSimilar(currentRoot, desiredRoot, MinAlignedDistance, MinAlignedAngle);
        }

        private bool AreSimilar(in Pose a, in Pose b, float posEpsilon = float.Epsilon, float rotEpsilon = float.Epsilon)
        {
            return Mathf.Abs(a.position.x - b.position.x) <= posEpsilon
                && Mathf.Abs(a.position.y - b.position.y) <= posEpsilon
                && Mathf.Abs(a.position.z - b.position.z) <= posEpsilon
                && Quaternion.Angle(a.rotation, b.rotation) <= rotEpsilon;
        }
    }
}
