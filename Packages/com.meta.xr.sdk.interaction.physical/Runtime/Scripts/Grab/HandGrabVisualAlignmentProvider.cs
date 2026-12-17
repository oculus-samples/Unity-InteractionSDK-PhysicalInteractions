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

namespace Meta.XR.Interaction.Grab
{
    /// <summary>
    /// Overrides the visual hand alignment for the first entry that accepts the interactor.
    /// </summary>
    public class HandGrabVisualAlignmentProvider : MonoBehaviour
    {
        [Serializable]
        public sealed class Entry
        {
            [Tooltip("Unfiltered matches any interactor for this hand alignment override without changing hover eligibility.")]
            [SerializeField]
            private InteractionFilter _filter =
                new InteractionFilter(UnfilteredInteractionFilter.Instance);
            [SerializeField]
            private HandGrabVisualAlignmentType _handAlignType;

            public InteractionFilter Filter
            {
                get => _filter;
                set => _filter = value;
            }

            public HandGrabVisualAlignmentType Alignment
            {
                get => _handAlignType;
                set => _handAlignType = value;
            }
        }

        [SerializeField] private List<Entry> _entries = new List<Entry>();

        /// <summary>Gets or replaces the ordered overrides. The first matching entry wins.</summary>
        public List<Entry> Entries
        {
            get => _entries;
            set => _entries = value ?? new List<Entry>();
        }

        /// <summary>Gets the first matching alignment override, including an explicit None.</summary>
        public bool TryGetAlignment(ulong interactorId, out HandGrabVisualAlignmentType alignment)
        {
            foreach (Entry entry in _entries)
            {
                if (entry?.Filter?.Accepts(interactorId) == true)
                {
                    alignment = entry.Alignment;
                    return true;
                }
            }
            alignment = default;
            return false;
        }

        private void Reset()
        {
            _entries = new List<Entry> { new Entry() };
        }
    }
}
