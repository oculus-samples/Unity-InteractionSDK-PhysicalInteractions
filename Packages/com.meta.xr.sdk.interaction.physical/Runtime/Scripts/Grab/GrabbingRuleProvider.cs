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
using Oculus.Interaction.GrabAPI;
using UnityEngine;

namespace Meta.XR.Interaction.Grab
{
    /// <summary>
    /// Identifies which grab type to look up in a <see cref="GrabbingRuleProvider"/>.
    /// </summary>
    [Flags]
    public enum SupportedGrabTypes
    {
        Pinch = 1 << 0,
        Palm = 1 << 1,
    }

    /// <summary>
    /// Data component that provides <see cref="GrabbingRule"/>s for selectors.
    /// Place on a <see cref="Interactable"/> GameObject to override the
    /// default grabbing rules used by <see cref="GrabPinchSelector"/>
    /// and <see cref="GrabPalmSelector"/>.
    /// Assign <see cref="GrabbingRule.UnsupportedRule"/> to disable a grab type.
    /// </summary>
    public class GrabbingRuleProvider : MonoBehaviour
    {
        [Serializable]
        public sealed class Entry
        {
            [Tooltip("Unfiltered matches any interactor for this grabbing rule override without changing hover eligibility.")]
            [SerializeField]
            private InteractionFilter _filter =
                new InteractionFilter(UnfilteredInteractionFilter.Instance);
            [SerializeField] private GrabbingRule _pinchGrabbingRule = GrabbingRule.DefaultPinchRule;
            [SerializeField] private GrabbingRule _palmGrabbingRule = GrabbingRule.DefaultPalmRule;

            public InteractionFilter Filter
            {
                get => _filter;
                set => _filter = value;
            }

            public GrabbingRule PinchRule
            {
                get => _pinchGrabbingRule;
                set => _pinchGrabbingRule = value;
            }
            public GrabbingRule PalmRule
            {
                get => _palmGrabbingRule;
                set => _palmGrabbingRule = value;
            }
        }

        [SerializeField] private List<Entry> _entries = new List<Entry>();

        /// <summary>Gets or replaces the ordered overrides. The first matching entry wins.</summary>
        public List<Entry> Entries
        {
            get => _entries;
            set => _entries = value ?? new List<Entry>();
        }

        /// <summary>Gets the first matching rule override, even if it disables the grab type.</summary>
        public bool TryGetRule(ulong interactorId, SupportedGrabTypes grabType, out GrabbingRule rule)
        {
            foreach (Entry entry in _entries)
            {
                if (entry?.Filter?.Accepts(interactorId) != true)
                {
                    continue;
                }

                if ((grabType & SupportedGrabTypes.Pinch) != 0)
                {
                    rule = entry.PinchRule;
                }
                else if ((grabType & SupportedGrabTypes.Palm) != 0)
                {
                    rule = entry.PalmRule;
                }
                else
                {
                    rule = GrabbingRule.UnsupportedRule;
                }
                return true;
            }

            rule = default;
            return false;
        }

        private void Reset()
        {
            _entries = new List<Entry> { new Entry() };
        }
    }
}
