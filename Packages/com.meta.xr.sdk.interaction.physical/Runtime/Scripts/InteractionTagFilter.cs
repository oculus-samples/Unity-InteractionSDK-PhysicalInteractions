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
using UnityEngine;

namespace Meta.XR.Interaction
{
    /// <summary>
    /// How an <see cref="InteractionTagFilter"/>'s required tags must be matched.
    /// </summary>
    public enum InteractionTagMatch
    {
        /// <summary>The interactor must have at least one of the required tags.</summary>
        Any,

        /// <summary>The interactor must have every one of the required tags.</summary>
        All,
    }

    /// <summary>
    /// Selects interactors by their tags: an interactor passes when it matches the required tags and
    /// does not match the excluded tags, each matched by any or all of its tags.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Where the tags come from: <see cref="Accepts"/> is given only an interactor id. It looks the id
    /// up with <see cref="UniqueId.TryGetInstance{TInstance}"/> as an
    /// <see cref="IInteractionTagSource"/> and reads its <see cref="IInteractionTagSource.Tags"/>
    /// (an <see cref="Interactor"/> is one). If no tag source is registered under the id, the
    /// interactor has no tags as far as this filter is concerned, so it does not pass. Code that
    /// already has a tag list can test it directly with <see cref="Passes"/>.
    /// </para>
    /// A filter with no required tags passes nothing in either mode, so an event listener that has not
    /// been given any tags services no interactor at all and does not make its interactable a
    /// candidate for anything. No excluded tags excludes nothing. Unassigned entries, such as deleted
    /// tags, are ignored.
    /// <para>
    /// Excluding with All rejects only interactors carrying every excluded tag: excluding RightHand
    /// and Grab with All rejects right-hand grabs, where Any would reject all right-hand and all grab
    /// interactors.
    /// </para>
    /// <para>
    /// Exclusion is why this is more than a tag intersection. Expressing "grabbable by the left hand,
    /// never the right" by required tags alone would mean tagging every object the right hand should
    /// ignore.
    /// </para>
    /// </remarks>
    [Serializable]
    public class InteractionTagFilter : IInteractionFilter
    {
        [Tooltip("The tags the interactor must have, matched per Required Match. Leave empty to " +
                 "match no interactor at all.")]
        [SerializeField]
        private InteractionTagList _requiredTags = new InteractionTagList();

        [Tooltip("Any: the interactor must have at least one of the required tags. " +
                 "All: the interactor must have every one of them.")]
        [SerializeField]
        private InteractionTagMatch _requiredMatch = InteractionTagMatch.Any;

        [Tooltip("The tags that reject the interactor, matched per Excluded Match. Leave empty to " +
                 "exclude nothing.")]
        [SerializeField]
        private InteractionTagList _excludedTags = new InteractionTagList();

        [Tooltip("Any: the interactor is rejected if it has at least one of the excluded tags. " +
                 "All: the interactor is rejected only if it has every one of them.")]
        [SerializeField]
        private InteractionTagMatch _excludedMatch = InteractionTagMatch.Any;

        /// <summary>
        /// Creates a filter that passes nothing until it is given required tags.
        /// </summary>
        public InteractionTagFilter() { }

        /// <summary>
        /// Creates a filter with the given required and excluded tags.
        /// </summary>
        public InteractionTagFilter(InteractionTagList requiredTags,
            InteractionTagList excludedTags = null,
            InteractionTagMatch requiredMatch = InteractionTagMatch.Any,
            InteractionTagMatch excludedMatch = InteractionTagMatch.Any)
        {
            _requiredTags = requiredTags ?? new InteractionTagList();
            _excludedTags = excludedTags ?? new InteractionTagList();
            _requiredMatch = requiredMatch;
            _excludedMatch = excludedMatch;
        }

        /// <summary>
        /// The tags an interactor must have, matched per <see cref="RequiredMatch"/>.
        /// </summary>
        public InteractionTagList RequiredTags => _requiredTags;

        /// <summary>
        /// Whether an interactor needs any or all of the <see cref="RequiredTags"/>.
        /// </summary>
        public InteractionTagMatch RequiredMatch => _requiredMatch;

        /// <summary>
        /// The tags that cause an interactor to be rejected, matched per <see cref="ExcludedMatch"/>.
        /// </summary>
        public InteractionTagList ExcludedTags => _excludedTags;

        /// <summary>
        /// Whether an interactor is rejected for having any or all of the <see cref="ExcludedTags"/>.
        /// </summary>
        public InteractionTagMatch ExcludedMatch => _excludedMatch;

        /// <summary>
        /// Returns whether the interactor with id <paramref name="interactorId"/> passes, judged by
        /// the tags of the <see cref="IInteractionTagSource"/> registered under that id. Returns false
        /// if none is registered.
        /// </summary>
        public bool Accepts(ulong interactorId)
        {
            return UniqueId.TryGetInstance(interactorId, out IInteractionTagSource source)
                && Passes(source.Tags);
        }

        /// <summary>
        /// Returns whether an interactor carrying <paramref name="tags"/> passes this filter.
        /// </summary>
        /// <param name="tags">The interactor's tags. May be null, which is treated as no tags.</param>
        public bool Passes(InteractionTagList tags)
        {
            return tags != null
                && Matches(tags, _requiredTags, _requiredMatch)
                && !Matches(tags, _excludedTags, _excludedMatch);
        }

        /// <summary>
        /// Returns whether <paramref name="tags"/> has any or all of <paramref name="candidates"/>.
        /// Unassigned candidates are ignored, and a list with no assigned candidates never matches.
        /// </summary>
        private static bool Matches(
            InteractionTagList tags, InteractionTagList candidates, InteractionTagMatch match)
        {
            bool anyAssigned = false;
            for (int i = 0; i < candidates.Count; i++)
            {
                InteractionTag candidate = candidates[i];
                if (candidate == null)
                {
                    continue;
                }

                anyAssigned = true;
                bool present = tags.Contains(candidate);
                if (match == InteractionTagMatch.Any && present)
                {
                    return true;
                }
                if (match == InteractionTagMatch.All && !present)
                {
                    return false;
                }
            }

            return anyAssigned && match == InteractionTagMatch.All;
        }
    }
}
