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
using Oculus.Interaction;
using Oculus.Interaction.GrabAPI;
using Oculus.Interaction.Input;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Meta.XR.Interaction.Grab
{
    /// <summary>
    /// Maps an input action's pressed state to pinch or palm finger grabs.
    /// </summary>
    public class InputActionFingerSelector : MonoBehaviour, IFingerGrabDriver
    {
        public enum FingerGrabType
        {
            Pinch = 1,
            Palm = 2,
        }

        [Tooltip("The action driving grab selection.")]
        [SerializeField]
        private InputActionReference _inputAction;

        [Tooltip("The interactor this selector drives.")]
        [SerializeField]
        private Interactor _interactor;

        [Tooltip("The finger grab type driven by this action.")]
        [SerializeField]
        private FingerGrabType _grabType = FingerGrabType.Pinch;

        [Tooltip("The grabbing rule used when no per-interactable override is present.")]
        [SerializeField]
        private GrabbingRule _fallbackRule = GrabbingRule.DefaultPalmRule;

        private bool _isPressed;
        private bool _isSelected;
        private GrabbingRule _activeRule;
        protected bool _started = false;

        public event Action WhenSelected = delegate { };
        public event Action WhenUnselected = delegate { };

        private InputAction Action => _inputAction != null ? _inputAction.action : null;

        private HandFingerFlags FingerMask => _grabType == FingerGrabType.Pinch
            ? HandFingerFlags.Thumb | HandFingerFlags.Index
            : _grabType == FingerGrabType.Palm
                ? HandFingerFlags.Middle | HandFingerFlags.Ring | HandFingerFlags.Pinky
                : HandFingerFlags.None;

        protected virtual void Awake()
        {
            _activeRule = _fallbackRule;
        }

        protected virtual void Start()
        {
            this.BeginStart(ref _started);
            this.AssertField(_inputAction, nameof(_inputAction));
            this.AssertField(_interactor, nameof(_interactor));
            this.EndStart(ref _started);
        }

        protected virtual void OnEnable()
        {
            if (_started)
            {
                _activeRule = _fallbackRule;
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
                _isPressed = false;
                SetSelected(false);
            }
        }

        private GrabbingRule GetRule(Interactable interactable) =>
            interactable.TryGetComponent(out GrabbingRuleProvider provider)
                && provider.TryGetRule(_interactor.Id, (SupportedGrabTypes)_grabType, out GrabbingRule rule)
                ? rule : _fallbackRule;

        private void HandleInteractableSet(Interactable interactable)
        {
            _activeRule = GetRule(interactable);
        }

        private void HandleInteractableUnset(Interactable interactable)
        {
            _activeRule = _fallbackRule;
            SetSelected(false);
        }

        private void HandlePreprocessed()
        {
            InputAction action = Action;
            _isPressed = action != null && action.IsPressed();
            SetSelected(_isPressed && FingerMask != HandFingerFlags.None &&
                !_activeRule.Equals(GrabbingRule.UnsupportedRule));
        }

        private void SetSelected(bool selected)
        {
            if (_isSelected == selected)
            {
                return;
            }

            _isSelected = selected;
            if (selected)
            {
                WhenSelected();
            }
            else
            {
                WhenUnselected();
            }
        }

        public Pose GetPose() => transform.GetPose();

        public bool TryComputeInteractable(Interactable interactable,
            out FingerGrabStrengthResult result, out Pose pose)
        {
            GrabbingRule rule = GetRule(interactable);
            HandFingerFlags fingers = FingerMask;
            if (Action == null || fingers == HandFingerFlags.None || rule.Equals(GrabbingRule.UnsupportedRule))
            {
                result = default;
                pose = Pose.identity;
                return false;
            }

            result = new FingerGrabStrengthResult(ComputeGrabStrength(rule, fingers),
                _isPressed ? fingers : HandFingerFlags.None);
            pose = GetPose();
            return true;
        }

        private float ComputeGrabStrength(in GrabbingRule rule, HandFingerFlags fingers)
        {
            if (!_isPressed)
            {
                return 0f;
            }

            bool anyOptional = false;
            bool anyRequired = false;
            for (int i = 0; i < Constants.NUM_FINGERS; i++)
            {
                FingerRequirement requirement = rule[(HandFinger)i];
                bool mapped = (fingers & (HandFingerFlags)(1 << i)) != 0;
                if (requirement == FingerRequirement.Optional)
                {
                    anyOptional |= mapped;
                }
                else if (requirement == FingerRequirement.Required)
                {
                    if (!mapped)
                    {
                        return 0f;
                    }
                    anyRequired = true;
                }
            }

            return (rule.SelectsWithOptionals ? anyOptional : anyRequired) ? 1f : 0f;
        }

        #region Inject

        public void InjectAllInputActionFingerSelector(InputActionReference inputAction,
            Interactor interactor, FingerGrabType grabType)
        {
            InjectInputAction(inputAction);
            InjectInteractor(interactor);
            InjectGrabType(grabType);
        }

        public void InjectAllInputActionFingerSelector(InputActionReference inputAction,
            Interactor interactor, FingerGrabType grabType, GrabbingRule fallbackRule)
        {
            InjectAllInputActionFingerSelector(inputAction, interactor, grabType);
            InjectFallbackRule(fallbackRule);
        }

        public void InjectInputAction(InputActionReference inputAction)
        {
            _inputAction = inputAction;
        }

        public void InjectInteractor(Interactor interactor)
        {
            _interactor = interactor;
        }

        public void InjectGrabType(FingerGrabType grabType)
        {
            _grabType = grabType;
        }

        public void InjectFallbackRule(GrabbingRule fallbackRule)
        {
            _fallbackRule = fallbackRule;
        }

        #endregion
    }
}
