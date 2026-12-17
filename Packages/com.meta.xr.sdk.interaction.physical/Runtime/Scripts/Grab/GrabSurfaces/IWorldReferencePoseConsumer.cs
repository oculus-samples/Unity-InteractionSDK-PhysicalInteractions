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

namespace Meta.XR.Interaction.Grab.GrabSurfaces
{
    /// <summary>
    /// Optional capability for grab surfaces that accept a reference pose independently
    /// of their authoring transform. Does not require other IGrabSurface implementations to opt in.
    /// </summary>
    internal interface IWorldReferencePoseConsumer
    {
        /// <summary>
        /// Overrides the reference with a world-space pose snapshot. Call again to update it;
        /// pass null to restore the live transform-based reference.
        /// </summary>
        void SetWorldReferencePose(Pose? worldReferencePose);
    }
}
