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

namespace Meta.XR.Interaction.Adapters
{
    /// <summary>
    /// Re-raises another <see cref="IPointable"/>'s pointer events, but only those from interactors an
    /// <see cref="IInteractionFilter"/> accepts. Lets legacy components that take an
    /// <see cref="IPointable"/>, such as debug visuals, react only to some interactors, for example
    /// only to interactors tagged Gaze.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Identifying the interactor.</b> A pointer event's <see cref="PointerEvent.Identifier"/> is
    /// the id of the interactor it came from, when the events originate from a v2
    /// <see cref="PointableElementConnection"/>: that connection sets the identifier to the
    /// interactor's <see cref="UniqueId"/>, and legacy elements such as Grabbable re-raise events
    /// with the same identifier. The filter is asked about that id, so a tag filter finds the
    /// interactor's tags through <see cref="UniqueId"/>. Events from legacy v1 interactors carry ids
    /// that are not registered with <see cref="UniqueId"/>, so tag filters do not accept them.
    /// Negative identifiers are never accepted.
    /// </para>
    /// <para>
    /// <b>One decision per hover.</b> The filter is asked once per interactor, when that interactor's
    /// <see cref="PointerEventType.Hover"/> arrives. Every later event from it is forwarded or dropped
    /// according to that decision, until its <see cref="PointerEventType.Unhover"/> or
    /// <see cref="PointerEventType.Cancel"/>, which ends the hover; the next hover is decided again.
    /// Events from an interactor whose hover was not seen, for example because this component was
    /// enabled partway through it, are dropped. So downstream components always receive complete
    /// sequences: a hover, then any moves and selections, then an unhover or cancel. If the filter's
    /// answer changes during a hover, that hover is not affected.
    /// </para>
    /// <para>
    /// <b>Disabling.</b> When disabled, this raises a <see cref="PointerEventType.Cancel"/> for each
    /// interactor whose events it is currently forwarding, so downstream components do not stay in a
    /// hovered or selected state.
    /// </para>
    /// </remarks>
    public class FilteredPointable : MonoBehaviour, IPointable
    {
        [SerializeField, Interface(typeof(IPointable))]
        [Tooltip("The pointable whose pointer events are filtered and re-raised, for example a Grabbable.")]
        private UnityEngine.Object _pointable;

        [Tooltip("Which interactors' events are forwarded. Unfiltered forwards every " +
                 "interactor's events.")]
        [SerializeField]
        private InteractionFilter _filter = new InteractionFilter();

        // Interactors whose current hover was accepted, by pointer identifier.
        private readonly HashSet<int> _accepted = new HashSet<int>();

        // Interactors whose current hover was rejected, by pointer identifier.
        private readonly HashSet<int> _rejected = new HashSet<int>();

        private IPointable Pointable => _pointable as IPointable;

        /// <summary>
        /// Which interactors' events are forwarded.
        /// </summary>
        public InteractionFilter Filter => _filter;

        public event Action<PointerEvent> WhenPointerEventRaised = delegate { };

        protected bool _started = false;

        protected virtual void Start()
        {
            this.BeginStart(ref _started);
            this.AssertField(Pointable, nameof(_pointable));
            this.AssertIsTrue(_filter.IsValid,
                "Filter is Custom, but no filter is assigned, so nothing is forwarded.");
            this.EndStart(ref _started);
        }

        protected virtual void OnEnable()
        {
            if (_started)
            {
                Pointable.WhenPointerEventRaised += HandlePointerEventRaised;
            }
        }

        protected virtual void OnDisable()
        {
            if (_started)
            {
                Pointable.WhenPointerEventRaised -= HandlePointerEventRaised;

                var accepted = new List<int>(_accepted);
                _accepted.Clear();
                _rejected.Clear();
                foreach (int identifier in accepted)
                {
                    WhenPointerEventRaised(new PointerEvent(identifier, PointerEventType.Cancel, Pose.identity));
                }
            }
        }

        private void HandlePointerEventRaised(PointerEvent evt)
        {
            int identifier = evt.Identifier;

            if (evt.Type == PointerEventType.Hover &&
                !_accepted.Contains(identifier) && !_rejected.Contains(identifier))
            {
                if (Accepts(identifier))
                {
                    _accepted.Add(identifier);
                }
                else
                {
                    _rejected.Add(identifier);
                }
            }

            bool forward = _accepted.Contains(identifier);

            if (evt.Type == PointerEventType.Unhover || evt.Type == PointerEventType.Cancel)
            {
                _accepted.Remove(identifier);
                _rejected.Remove(identifier);
            }

            if (forward)
            {
                WhenPointerEventRaised(evt);
            }
        }

        private bool Accepts(int identifier)
        {
            return identifier >= 0 && _filter.Accepts((ulong)identifier);
        }

        #region Inject

        public void InjectAllFilteredPointable(IPointable pointable, IInteractionFilter filter)
        {
            InjectPointable(pointable);
            InjectFilter(filter);
        }

        public void InjectPointable(IPointable pointable)
        {
            _pointable = pointable as UnityEngine.Object;
        }

        /// <summary>
        /// Sets the filter, as <see cref="InteractionFilter.Set"/> does. Takes effect from the next
        /// hover; hovers already decided are not affected.
        /// </summary>
        public void InjectFilter(IInteractionFilter filter)
        {
            _filter.Set(filter);
        }

        #endregion
    }
}
