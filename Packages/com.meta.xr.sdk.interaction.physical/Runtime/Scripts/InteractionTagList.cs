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
using UnityEngine;

namespace Meta.XR.Interaction
{
    /// <summary>
    /// A serializable list of <see cref="InteractionTag"/>s, drawn in the inspector as a multi-select
    /// dropdown of the tags defined in the project.
    /// </summary>
    /// <remarks>
    /// This wrapper exists so that the dropdown can be a property drawer: an attribute placed on a bare
    /// <c>List&lt;InteractionTag&gt;</c> field would be applied to each element instead of the list.
    /// </remarks>
    [Serializable]
    public class InteractionTagList
    {
        [SerializeField]
        private List<InteractionTag> _tags = new List<InteractionTag>();

        /// <summary>
        /// Creates an empty list.
        /// </summary>
        public InteractionTagList() { }

        /// <summary>
        /// Creates a list containing the given tags.
        /// </summary>
        public InteractionTagList(params InteractionTag[] tags)
        {
            if (tags != null)
            {
                _tags.AddRange(tags);
            }
        }

        /// <summary>
        /// The number of entries, which may include unassigned ones.
        /// </summary>
        public int Count => _tags.Count;

        /// <summary>
        /// The entry at <paramref name="index"/>, which may be null if unassigned.
        /// </summary>
        public InteractionTag this[int index] => _tags[index];

        /// <summary>
        /// Returns whether this list contains <paramref name="tag"/>. An unassigned or destroyed
        /// <paramref name="tag"/> is never contained.
        /// </summary>
        public bool Contains(InteractionTag tag)
        {
            if (tag == null)
            {
                return false;
            }

            for (int i = 0; i < _tags.Count; i++)
            {
                if (_tags[i] == tag)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Adds <paramref name="tag"/> if it is assigned and not already present.
        /// </summary>
        public void Add(InteractionTag tag)
        {
            if (tag != null && !Contains(tag))
            {
                _tags.Add(tag);
            }
        }

        /// <summary>
        /// Removes <paramref name="tag"/> if present.
        /// </summary>
        public void Remove(InteractionTag tag)
        {
            if (tag != null)
            {
                _tags.Remove(tag);
            }
        }
    }
}
