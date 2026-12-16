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
using Oculus.Interaction.Input;
using UnityEngine;
using UnityEngine.Pool;
using HandData = Meta.XR.Interaction.Input.HandData;
using IHand = Meta.XR.Interaction.Input.IHand;

namespace Meta.XR.Interaction.Grab
{
    /// <summary>
    /// Hand-based distance grab interactor that combines a single shared
    /// <see cref="ICandidateProvider"/> with multiple finger grab drivers
    /// to select and grab remote interactables. Unlike near-grab (where each driver may have its own
    /// detector volume), every driver shares the same candidate provider: drivers
    /// are configured as a flat array and the per-driver candidates are
    /// aggregated by a <see cref="HandGrabComputeCandidate"/>. As an <see cref="IHand"/> it
    /// exposes the tracked hand aligned toward the current grab pose.
    /// </summary>
    public class DistanceHandGrabInteractor : GrabInteractor, IHand
    {
        [Tooltip("The tracked hand used for grab pose computation.")]
        [SerializeField, Interface(typeof(IHand))]
        private UnityEngine.Object _hand;
        private IHand Hand { get; set; }

        [Header("Detection")]

        [Tooltip("The shared provider that supplies far-field candidates to all drivers.")]
        [SerializeField, Optional, Interface(typeof(ICandidateProvider))]
        private UnityEngine.Object _candidateProvider;
        private ICandidateProvider CandidateProvider { get; set; }

        [Header("Grab Drivers")]

        [Tooltip("Finger grab drivers. All drivers share the candidate provider configured above.")]
        [SerializeField]
        [Interface(typeof(IFingerGrabDriver))]
        private UnityEngine.Object[] _drivers = Array.Empty<UnityEngine.Object>();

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
            if (CandidateProvider == null)
            {
                CandidateProvider = _candidateProvider as ICandidateProvider;
            }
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
            this.AssertField(CandidateProvider, nameof(_candidateProvider));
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
            var firstCandidateProvider = new FirstCandidateProvider(this);
            int count = _drivers.Length;

            FingerDriverGroup.DriverEntry[] groupEntries = new FingerDriverGroup.DriverEntry[count];
            for (int i = 0; i < count; i++)
            {
                groupEntries[i] = new FingerDriverGroup.DriverEntry(
                    _drivers[i] as IFingerGrabDriver, firstCandidateProvider);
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
        /// Sets all required dependencies for <see cref="DistanceHandGrabInteractor"/>.
        /// </summary>
        public void InjectAllDistanceHandGrabInteractor(IHand hand,
            ICandidateProvider candidateProvider,
            IFingerGrabDriver[] drivers,
            HandGrabVisualAlignmentType alignment, InteractorMovementProvider movement)
        {
            InjectHand(hand);
            InjectCandidateProvider(candidateProvider);
            InjectDrivers(drivers);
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
        /// Sets the shared grab candidate provider.
        /// </summary>
        public void InjectCandidateProvider(ICandidateProvider candidateProvider)
        {
            _candidateProvider = candidateProvider as UnityEngine.Object;
            CandidateProvider = candidateProvider;
        }

        /// <summary>
        /// Sets the finger grab drivers.
        /// </summary>
        public void InjectDrivers(IFingerGrabDriver[] drivers)
        {
            _drivers = new UnityEngine.Object[drivers.Length];
            for (int i = 0; i < drivers.Length; i++)
            {
                _drivers[i] = drivers[i] as UnityEngine.Object;
            }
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

        private class FirstCandidateProvider : ICandidateProvider
        {
            private readonly DistanceHandGrabInteractor _interactor;
            private readonly List<CandidateData> _rentedCandidates = new();
            private readonly ObjectPool<CandidateData> _candidatePool;
            private readonly Func<CandidateData> _candidateFactory;

            public FirstCandidateProvider(DistanceHandGrabInteractor interactor)
            {
                _interactor = interactor;
                _candidatePool = new(
                    createFunc: () => new CandidateData(),
                    actionOnGet: candidate => _rentedCandidates.Add(candidate),
                    actionOnRelease: candidate => candidate.Interactable = null);
                _candidateFactory = _candidatePool.Get;
            }

            public void GetCandidates(Func<CandidateData> factory, Predicate<Interactable> filter, IList<CandidateData> candidates)
            {
                ListPool<CandidateData>.Get(out var intermediaryCandidates);
                int firstRentalIndex = _rentedCandidates.Count;
                try
                {
                    _interactor.CandidateProvider?.GetCandidates(_candidateFactory, filter, intermediaryCandidates);
                    if (intermediaryCandidates.Count > 0)
                    {
                        CandidateData candidate = factory();
                        candidate.CopyFrom(intermediaryCandidates[0]);
                        candidates.Add(candidate);
                    }
                }
                finally
                {
                    for (int i = firstRentalIndex; i < _rentedCandidates.Count; i++)
                    {
                        _candidatePool.Release(_rentedCandidates[i]);
                    }
                    _rentedCandidates.RemoveRange(firstRentalIndex, _rentedCandidates.Count - firstRentalIndex);
                    ListPool<CandidateData>.Release(intermediaryCandidates);
                }
            }
        }
    }
}
