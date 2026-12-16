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
using HandJointId = Oculus.Interaction.Input.HandJointId;

namespace Meta.XR.Interaction.Input
{
    /// <summary>
    /// Maps a hand skeleton's joints onto the <see cref="Transform"/>s that represent them,
    /// bridging <see cref="HandData"/>'s joint IDs and Unity's transform hierarchy.
    /// </summary>
    /// <remarks>
    /// Consumers that need to read or drive individual bones — hand visuals, and physics
    /// components that attach bodies and colliders per joint — take one of these rather than
    /// each carrying its own list of bones.
    /// </remarks>
    public interface IHandJointTransforms
    {
        /// <summary>
        /// The <see cref="Transform"/> representing <paramref name="jointId"/>, or null if that
        /// joint is not mapped.
        /// </summary>
        Transform GetTransform(HandJointId jointId);
    }
}
