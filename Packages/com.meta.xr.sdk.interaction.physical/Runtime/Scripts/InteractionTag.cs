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

using UnityEngine;

namespace Meta.XR.Interaction
{
    /// <summary>
    /// An interaction tag, such as "Gaze", "LeftHand" or "NearPointer", used by
    /// <see cref="InteractionTagFilter"/> to decide which interactors and interactables may associate.
    /// </summary>
    /// <remarks>
    /// The asset reference is the identity, so two packages can define tags independently without
    /// colliding and no central name table or registry is needed. Tags carry no data; meaning comes
    /// from the <see cref="InteractionTagList"/>s that contain them and the filters that name them.
    /// </remarks>
    [CreateAssetMenu(
        menuName = "Meta/XR/Interaction/Interaction Tag",
        fileName = "New Interaction Tag")]
    public class InteractionTag : ScriptableObject
    {
    }
}
