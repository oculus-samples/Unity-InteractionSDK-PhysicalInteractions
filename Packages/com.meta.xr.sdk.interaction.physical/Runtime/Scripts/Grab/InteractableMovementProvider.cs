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

namespace Meta.XR.Interaction.Grab
{
    /// <summary>
    /// Overrides grab movement using the first entry that accepts the interactor.
    /// Live movements belong to the interactors.
    /// </summary>
    public class InteractableMovementProvider : MonoBehaviour
    {
        [Serializable]
        public sealed class Entry
        {
            [Tooltip("Unfiltered matches any interactor for this movement override without changing hover eligibility.")]
            [SerializeField]
            private InteractionFilter _filter =
                new InteractionFilter(UnfilteredInteractionFilter.Instance);
            [SerializeField]
            private SelectorMovementProvider _selectorMovementProvider =
                new SelectorMovementProvider();

            public InteractionFilter Filter
            {
                get => _filter;
                set => _filter = value;
            }

            public SelectorMovementProvider MovementProvider
            {
                get => _selectorMovementProvider;
                set => _selectorMovementProvider = value;
            }
        }

        [SerializeField] private List<Entry> _entries = new List<Entry> { new Entry() };

        /// <summary>Gets or replaces the ordered overrides. The first matching entry wins.</summary>
        public List<Entry> Entries
        {
            get => _entries;
            set => _entries = value ?? new List<Entry>();
        }

        /// <summary>Resolves the override without creating a movement.</summary>
        public bool TryGetMovementProvider(ulong interactorId, out IMovementProvider provider)
        {
            foreach (Entry entry in _entries)
            {
                if (entry?.Filter?.Accepts(interactorId) == true)
                {
                    provider = entry.MovementProvider;
                    return true;
                }
            }
            provider = null;
            return false;
        }
    }
}
