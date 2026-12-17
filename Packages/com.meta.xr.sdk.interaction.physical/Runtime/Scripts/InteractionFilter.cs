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

namespace Meta.XR.Interaction
{
    /// <summary>
    /// How an <see cref="InteractionFilter"/> chooses which interactors it accepts.
    /// </summary>
    public enum InteractionFilterMode
    {
        /// <summary>By the interactor's tags, with an <see cref="InteractionTagFilter"/>.</summary>
        Tags,

        /// <summary>By a provided <see cref="IInteractionFilter"/>.</summary>
        Custom,

        /// <summary>
        /// Every interactor. This also makes the interactable hoverable by every interactor.
        /// </summary>
        Unfiltered,
    }

    /// <summary>
    /// A serializable filter that accepts interactors by tags, by a custom
    /// <see cref="IInteractionFilter"/>, or unconditionally, per its <see cref="Mode"/>. Use it as a
    /// field wherever a component lets the Inspector choose which interactors it wants events from.
    /// </summary>
    /// <remarks>
    /// <see cref="Accepts"/> forwards to <see cref="ActiveFilter"/>, which is looked up on every call,
    /// so changing the mode or the custom filter applies to the next question asked. Custom mode
    /// with no filter assigned accepts nothing.
    /// </remarks>
    [Serializable]
    public sealed class InteractionFilter : IInteractionFilter
    {
        [Tooltip("How interactors are chosen. Unfiltered accepts every interactor, which also " +
                 "makes the interactable hoverable by every interactor.")]
        [SerializeField]
        private InteractionFilterMode _mode = InteractionFilterMode.Tags;

        [Tooltip("Accepts interactors by the tags they carry. With no required tags, accepts " +
                 "nothing.")]
        [SerializeField]
        private InteractionTagFilter _tagFilter = new InteractionTagFilter();

        [Tooltip("Decides which interactors are accepted. With none assigned, accepts nothing.")]
        [SerializeField, Interface(typeof(IInteractionFilter))]
        private UnityEngine.Object _customFilter;

        [NonSerialized]
        private IInteractionFilter _injectedFilter;

        public InteractionFilterMode Mode => _mode;

        /// <summary>
        /// The filter used in Tags mode. Kept when the mode changes, so switching back restores it.
        /// </summary>
        public InteractionTagFilter TagFilter => _tagFilter;

        /// <summary>
        /// The filter <see cref="Accepts"/> forwards to for the current <see cref="Mode"/>, or null in
        /// Custom mode with no filter assigned.
        /// </summary>
        public IInteractionFilter ActiveFilter
        {
            get
            {
                switch (_mode)
                {
                    case InteractionFilterMode.Tags:
                        return _tagFilter;
                    case InteractionFilterMode.Custom:
                        return _injectedFilter ?? _customFilter as IInteractionFilter;
                    case InteractionFilterMode.Unfiltered:
                        return UnfilteredInteractionFilter.Instance;
                    default:
                        return null;
                }
            }
        }

        /// <summary>
        /// False in Custom mode with no filter assigned, which accepts nothing.
        /// </summary>
        public bool IsValid => _mode != InteractionFilterMode.Custom || ActiveFilter != null;

        public InteractionFilter() { }

        /// <summary>
        /// Creates a filter set from <paramref name="filter"/>, as <see cref="Set"/> does.
        /// </summary>
        public InteractionFilter(IInteractionFilter filter)
        {
            Set(filter);
        }

        /// <inheritdoc />
        public bool Accepts(ulong interactorId)
        {
            IInteractionFilter filter = ActiveFilter;
            return filter != null && filter.Accepts(interactorId);
        }

        /// <summary>
        /// Sets the mode from <paramref name="filter"/>:
        /// <see cref="UnfilteredInteractionFilter.Instance"/> is Unfiltered, an
        /// <see cref="InteractionTagFilter"/> is Tags, another <see cref="InteractionFilter"/> is
        /// copied, and anything else, including null, is Custom.
        /// </summary>
        public void Set(IInteractionFilter filter)
        {
            if (ReferenceEquals(filter, this))
            {
                return;
            }

            _customFilter = null;
            _injectedFilter = null;

            switch (filter)
            {
                case UnfilteredInteractionFilter _:
                    _mode = InteractionFilterMode.Unfiltered;
                    break;
                case InteractionTagFilter tagFilter:
                    _mode = InteractionFilterMode.Tags;
                    _tagFilter = tagFilter;
                    break;
                case InteractionFilter other:
                    _mode = other._mode;
                    _tagFilter = other._tagFilter;
                    _customFilter = other._customFilter;
                    _injectedFilter = other._injectedFilter;
                    break;
                default:
                    _mode = InteractionFilterMode.Custom;
                    _customFilter = filter as UnityEngine.Object;
                    if (_customFilter == null)
                    {
                        _injectedFilter = filter;
                    }
                    break;
            }
        }
    }
}
