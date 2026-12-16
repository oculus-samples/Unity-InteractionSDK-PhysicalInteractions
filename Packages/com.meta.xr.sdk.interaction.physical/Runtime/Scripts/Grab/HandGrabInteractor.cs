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
using Oculus.Interaction.Input;
using System;
using UnityEngine;
using static Oculus.Interaction.Telemetry.ISDKTelemetryConstants;
using HandData = Meta.XR.Interaction.Input.HandData;
using IHand = Meta.XR.Interaction.Input.IHand;

namespace Meta.XR.Interaction.Grab
{
    /// <summary>
    /// Hand-based near grab interactor that uses finger detection drivers to
    /// evaluate grab strength and compute hand-grab poses. As an <see cref="IHand"/> it
    /// exposes the tracked hand aligned toward the current grab pose.
    /// </summary>
    public class HandGrabInteractor : GrabInteractor, IHand
    {
        /// <summary>
        /// Serialized pairing of a finger grab driver with its optional near-grab
        /// candidate provider, configured per interactor in the inspector.
        /// </summary>
        [Serializable]
        public class DriverEntry
        {
            [SerializeField]
            [Interface(typeof(IFingerGrabDriver))]
            private UnityEngine.Object _driver;
            private IFingerGrabDriver _iDriver;
            /// <summary>The finger grab driver for this entry.</summary>
            public IFingerGrabDriver Driver
            {
                get
                {
                    _iDriver = _iDriver ?? _driver as IFingerGrabDriver;
                    return _iDriver;
                }
                set => _iDriver = value;
            }

            [SerializeField, Optional]
            [Interface(typeof(ICandidateProvider))]
            private UnityEngine.Object _candidateProvider;
            private ICandidateProvider _injectedCandidateProvider;

            /// <summary>The optional source of this driver's ordered near-grab hits.</summary>
            public ICandidateProvider CandidateProvider
            {
                get => _injectedCandidateProvider ?? _candidateProvider as ICandidateProvider;
                set => _injectedCandidateProvider = value;
            }
        }

        [Tooltip("The tracked hand used for grab pose computation.")]
        [SerializeField, Interface(typeof(IHand))]
        private UnityEngine.Object _hand;
        private IHand Hand { get; set; }

        [Header("Grab Drivers")]

        [Tooltip("Finger grab driver entries, each with an optional ordered near-hit provider.")]
        [SerializeField]
        private DriverEntry[] _driverEntries = Array.Empty<DriverEntry>();

        [Header("Visual")]

        [Tooltip("How the visual hand aligns when the interactable has no matching override.")]
        [SerializeField]
        private HandGrabVisualAlignmentType _defaultHandAlignType = HandGrabVisualAlignmentType.AlignHandOnReach;

        [Header("Movement")]

        [Tooltip("Default grab movement, overridden by an InteractableMovementProvider when present.")]
        [SerializeField]
        private InteractorMovementProvider _movement = new InteractorMovementProvider();

        private HandGrabVisual _grabVisual;
        private FingerDriverGroup _fingerDriverGroup;
        private FrozenPose _frozenPose;
        private HandGrabPoseResultComputer _handGrabPoseResultComputer;
        private GrabSlide _targetPoseProvider;

        /// <summary>Evaluates a candidate's grab pose independently of visual alignment. Available after Start.</summary>
        public InteractableResultDelegate<HandGrabPoseResult> HandGrabPoseComputer { get; private set; }

        /// <summary>Evaluates a candidate's grab strength and participating fingers. Available after Start.</summary>
        public InteractableResultDelegate<FingerGrabStrengthResult> FingerGrabStrengthComputer { get; private set; }

        public Transform TrackingSpace => _grabVisual?.TrackingSpace;
        public HandData HandData => _grabVisual?.HandData;
        public event Action WhenHandUpdated = delegate { };

        protected override void Awake()
        {
            if (Hand == null)
            {
                Hand = _hand as IHand;
            }
            base.Awake();
        }

        protected override void Start()
        {
            // Allow injection after Awake, but wire the selector and pose providers before base.Start validates them.
            BuildGrabPipeline();
            this.BeginStart(ref _started, () => base.Start());
            this.AssertField(Hand, nameof(_hand));
            _movement.Initialize(this);
            this.EndStart(ref _started);
        }

        protected override void OnDestroy()
        {
            _movement?.Dispose();
            _grabVisual?.Dispose();
            _targetPoseProvider?.Dispose();
            _handGrabPoseResultComputer?.Dispose();
            _frozenPose?.Dispose();
            _fingerDriverGroup?.Dispose();
            base.OnDestroy();
        }

        private void BuildGrabPipeline()
        {
            // Stage 1: build the finger drivers that detect/score grabs and act as the selector.
            BuildFingerDriverGroup();
            // Stage 2: build the origin-pose freeze, hand-pose scorer, and sliding target-pose provider.
            BuildHandGrabPosePipeline();
            // Stage 3: wire candidate selection + the above into the base interactor.
            InjectGrabPipeline();
            // Stage 4: attach the visual hand (no effect on selection/movement).
            CreateGrabVisual();
        }

        private void BuildFingerDriverGroup()
        {
            int count = _driverEntries.Length;

            FingerDriverGroup.DriverEntry[] groupEntries = new FingerDriverGroup.DriverEntry[count];
            for (int i = 0; i < count; i++)
            {
                DriverEntry entry = _driverEntries[i];
                groupEntries[i] = new FingerDriverGroup.DriverEntry(entry.Driver, entry.CandidateProvider);
            }

            // Aggregates selection, finger strength, and the winning driver's pose and hits.
            _fingerDriverGroup = new FingerDriverGroup(this, groupEntries, this.DefaultInteractionFilter());
            FingerGrabStrengthComputer = _fingerDriverGroup.TryComputeInteractable;
        }

        private void BuildHandGrabPosePipeline()
        {
            // Freezes the grab origin pose relative to the wrist during select so finger motion doesn't drift the held object.
            _frozenPose = new FrozenPose(this, _fingerDriverGroup.GetPose, Hand);
            // Computes the per-candidate hand pose/target pose, falling back to the winning driver's hit pose when an object has no IHandGrabPose.
            _handGrabPoseResultComputer = new HandGrabPoseResultComputer(this, Hand, _frozenPose.GetPose,
                _fingerDriverGroup.GetWinningCandidate);
            HandGrabPoseComputer = _handGrabPoseResultComputer.TryComputeInteractable;
            // Target-pose provider: locks the target on select and optionally slides toward updated poses; swap to change held-object follow/slide behavior.
            _targetPoseProvider = new GrabSlide(this, Hand, HandGrabPoseComputer);
        }

        private void InjectGrabPipeline()
        {
            // Best-candidate selector: ranks the winning driver's candidates by hand-grab pose result.
            HandGrabComputeCandidate candidateComputer = new HandGrabComputeCandidate(_fingerDriverGroup, HandGrabPoseComputer);

            // Final wiring: (best-candidate, FingerDriverGroup as selector, frozen origin pose, slide target pose).
            this.InjectAllGrabInteractor(
                candidateComputer.TryComputeBestCandidate,
                _fingerDriverGroup,
                _frozenPose.GetPose,
                _targetPoseProvider.GetPose);
        }

        private void CreateGrabVisual()
        {
            // Drives visual-hand wrist/finger alignment from finger strength + hand-grab pose; visual only, does not affect selection or movement.
            _grabVisual = new HandGrabVisual(this, Hand, _defaultHandAlignType,
                HandGrabPoseComputer, FingerGrabStrengthComputer);
            _grabVisual.WhenHandUpdated += () => WhenHandUpdated.Invoke();
        }

        #region Inject

        /// <summary>
        /// Sets all required dependencies for <see cref="HandGrabInteractor"/>.
        /// </summary>
        public void InjectAllHandGrabInteractor(IHand hand, DriverEntry[] driverEntries,
            HandGrabVisualAlignmentType alignment, InteractorMovementProvider movement)
        {
            InjectHand(hand);
            InjectDriverEntries(driverEntries);
            InjectDefaultHandAlignType(alignment);
            InjectMovement(movement);
        }

        /// <summary>
        /// Sets the tracked hand.
        /// </summary>
        public void InjectHand(IHand hand)
        {
            _hand = hand as UnityEngine.Object;
            Hand = hand;
        }

        /// <summary>
        /// Sets the grab driver entries.
        /// </summary>
        public void InjectDriverEntries(DriverEntry[] driverEntries)
        {
            _driverEntries = driverEntries;
        }

        /// <summary>Sets the default alignment for the visual hand.</summary>
        public void InjectDefaultHandAlignType(HandGrabVisualAlignmentType alignment)
        {
            _defaultHandAlignType = alignment;
        }

        /// <summary>Sets the movement configuration and lifecycle helper.</summary>
        public void InjectMovement(InteractorMovementProvider movement)
        {
            _movement = movement;
        }

        #endregion
    }
}
