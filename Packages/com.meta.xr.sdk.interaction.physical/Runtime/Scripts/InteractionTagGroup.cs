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

using System.Collections.Generic;
using UnityEngine;

namespace Meta.XR.Interaction
{
    /// <summary>
    /// A named group of <see cref="InteractionTag"/>s, shown as a category in the editor's tag
    /// dropdown.
    /// </summary>
    /// <remarks>
    /// Groups reference standalone tag assets rather than owning them, so grouping a tag never
    /// changes how it is referenced. A package can ship its own group alongside its tags. Tags in no
    /// group are listed under "Other".
    /// </remarks>
    [CreateAssetMenu(
        menuName = "Meta/XR/Interaction/Interaction Tag Group",
        fileName = "New Interaction Tag Group")]
    public class InteractionTagGroup : ScriptableObject
    {
        [Tooltip("The tags in this group, in the order they are listed.")]
        [SerializeField]
        private List<InteractionTag> _tags = new List<InteractionTag>();

        [Tooltip("Groups are listed in ascending order of this value, then by name. Groups inside " +
                 "packages are always listed before groups in the project.")]
        [SerializeField]
        private int _displayOrder = 0;

        public IReadOnlyList<InteractionTag> Tags => _tags;

        public int DisplayOrder => _displayOrder;
    }
}
