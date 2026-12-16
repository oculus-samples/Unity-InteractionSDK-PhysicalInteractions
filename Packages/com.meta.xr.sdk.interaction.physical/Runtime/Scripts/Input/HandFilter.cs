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
using UnityEngine;

namespace Meta.XR.Interaction.Input
{
    /// <summary>
    /// A node in a hand pipeline: it subscribes to an upstream <see cref="IHand"/>, takes its own
    /// copy of the data, optionally processes it, and raises its own update for whatever is
    /// downstream.
    /// </summary>
    /// <remarks>
    /// The copy is what makes a chain safe: <see cref="HandData"/> is a reference type, so without
    /// one every node would be mutating the source's array. A subclass whose spaces already match
    /// the input can skip the space conversion via <see cref="PassthroughInputHand"/>, and a
    /// subclass that produces its own data rather than deriving it can skip the transfer via
    /// <see cref="TransferInputHand"/>. Neither skips the copy itself.
    /// </remarks>
    public abstract class HandFilter : MonoBehaviour, IHand
    {
        [Header("Hand Source")]
        [SerializeField, Interface(typeof(IHand))]
        [Tooltip("The upstream hand this filter reads from.")]
        private UnityEngine.Object _inputHand;
        private IHand _input;

        [Header("Coordinate System")]
        [SerializeField, Optional]
        [Tooltip("Tracking space to express this filter's joints in. Defaults to the input's.")]
        private Transform _trackingSpaceOverride = null;

        [SerializeField]
        [Tooltip("Joint space this filter's data is converted into before processing.")]
        private JointSpace _jointSpace;

        private Transform _resolvedTrackingSpace;
        private HandData _handData;

        protected bool _started = false;

        public event Action WhenHandUpdated = delegate { };

        /// <summary>
        /// The upstream hand. Assigning rewires the subscription, and on a filter that is already
        /// running takes an immediate update, so a chain rebuilt at runtime does not show stale
        /// data until the next source event.
        /// </summary>
        public IHand InputHand
        {
            get => _input;
            set
            {
                if (_input == value)
                {
                    return;
                }

                Unsubscribe();
                _input = value;
                _inputHand = value as UnityEngine.Object;

                // Dropped so the new input's tracking space is resolved on its first update.
                // Retaining it would rebase the new source into the old source's space.
                _resolvedTrackingSpace = null;

                // Only wire up a filter that is already running. Before Start, or while disabled,
                // OnEnable does it instead: subscribing here would publish an update before the
                // subclass has been initialised, and would double up with the one OnEnable adds.
                if (_started && isActiveAndEnabled)
                {
                    Subscribe();
                    Prime();
                }
            }
        }

        public Transform TrackingSpace =>
            _trackingSpaceOverride != null ? _trackingSpaceOverride :
            _resolvedTrackingSpace != null ? _resolvedTrackingSpace : transform;

        public HandData HandData => _handData;

        /// <summary>
        /// The joint space this filter converts into, which a subclass may pin.
        /// </summary>
        public JointSpace JointSpace => ForceJointSpace ?? _jointSpace;

        /// <summary>
        /// Overridden by subclasses that only work in one joint space, removing the choice from
        /// the Inspector rather than trusting it to be authored correctly.
        /// </summary>
        protected virtual JointSpace? ForceJointSpace => null;

        /// <summary>
        /// Whether this filter derives its data from the input. False for a subclass that produces
        /// hand data from somewhere else and only uses the input for timing.
        /// </summary>
        protected virtual bool TransferInputHand => true;

        /// <summary>
        /// Whether the tracking- and joint-space conversion may be skipped when the input already
        /// matches this filter's spaces. The copy still happens.
        /// </summary>
        protected virtual bool PassthroughInputHand => false;

        /// <summary>
        /// Processes the copied data. Returning false vetoes propagation, so a subclass that
        /// produces its results later in the frame can suppress the update and raise its own.
        /// </summary>
        protected abstract bool ProcessFilter();

        protected virtual void OnValidate()
        {
            if (ForceJointSpace.HasValue)
            {
                _jointSpace = ForceJointSpace.Value;
            }
        }

        protected virtual void Awake()
        {
            if (_input == null)
            {
                _input = _inputHand as IHand;
            }
        }

        protected virtual void Start()
        {
            this.BeginStart(ref _started);
            this.AssertField(_input, nameof(_inputHand));
            this.EndStart(ref _started);
        }

        protected virtual void OnEnable()
        {
            if (_started)
            {
                Subscribe();
                Prime();
            }
        }

        protected virtual void OnDisable()
        {
            if (_started)
            {
                Unsubscribe();
            }
        }

        /// <summary>
        /// Raises <see cref="WhenHandUpdated"/>. Exposed so a subclass that defers its work to a
        /// later point in the frame can announce the result itself.
        /// </summary>
        protected void OnHandUpdated()
        {
            WhenHandUpdated();
        }

        private void Subscribe()
        {
            if (_input != null)
            {
                _input.WhenHandUpdated += HandleInputHandUpdated;
            }
        }

        private void Unsubscribe()
        {
            if (_input != null)
            {
                _input.WhenHandUpdated -= HandleInputHandUpdated;
            }
        }

        /// <summary>
        /// Takes an immediate update so the chain converges on enable rather than a frame later.
        /// Matters most when the source is not currently pushing, as during tracking loss.
        /// </summary>
        private void Prime()
        {
            if (_input != null)
            {
                HandleInputHandUpdated();
            }
        }

        protected virtual void HandleInputHandUpdated()
        {
            // A source may raise before it has data, and a subscriber earlier in the same dispatch
            // may have disabled this filter.
            if (!isActiveAndEnabled || _input.HandData == null)
            {
                return;
            }

            if (_resolvedTrackingSpace == null)
            {
                _resolvedTrackingSpace = _input.TrackingSpace;
            }

            HandData input = _input.HandData;

            if (PassthroughInputHand &&
                _input.TrackingSpace == TrackingSpace &&
                input.JointSpace == JointSpace)
            {
                if (_handData == null)
                {
                    _handData = CopyOf(input);
                }
                else
                {
                    _handData.CopyFrom(input);
                }
            }
            else
            {
                // Allocated from the input even when nothing is transferred, so handedness and the
                // joint array are right before a subclass starts writing into them.
                if (_handData == null)
                {
                    _handData = CopyOf(input);
                }

                if (TransferInputHand)
                {
                    _handData.CopyFrom(input);
                    _handData.ChangeTrackingSpace(_input.TrackingSpace, TrackingSpace);
                    _handData.SetJointSpace(JointSpace);
                }
            }

            if (ProcessFilter())
            {
                OnHandUpdated();
            }
        }

        private static HandData CopyOf(HandData source)
        {
            HandData copy = new HandData(source.Handedness);
            copy.CopyFrom(source);
            return copy;
        }

        #region Inject

        public void InjectAllHandFilter(IHand inputHand, JointSpace jointSpace)
        {
            // Joint space first: injecting into a filter that is already running primes on
            // assignment, and priming against a joint space that is about to change publishes
            // one update in the wrong space.
            InjectJointSpace(jointSpace);
            InjectInputHand(inputHand);
        }

        public void InjectInputHand(IHand hand)
        {
            InputHand = hand;
        }

        public void InjectJointSpace(JointSpace jointSpace)
        {
            _jointSpace = jointSpace;
        }

        public void InjectOptionalTrackingSpaceOverride(Transform trackingSpaceOverride)
        {
            _trackingSpaceOverride = trackingSpaceOverride;
        }

        #endregion
    }
}
