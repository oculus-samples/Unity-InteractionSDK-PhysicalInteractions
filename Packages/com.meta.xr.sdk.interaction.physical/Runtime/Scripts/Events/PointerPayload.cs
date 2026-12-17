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

namespace Meta.XR.Interaction.Events
{
    /// <summary>
    /// Payload carrying the origin and target poses of a pointer interaction.
    /// </summary>
    public class PointerPayload : Payload<PointerPayload>
    {
        /// <summary>The pose the pointer originates from.</summary>
        public Pose Origin;

        /// <summary>The pose the pointer targets.</summary>
        public Pose Target;

        /// <inheritdoc/>
        protected override void CopyTo(PointerPayload target)
        {
            target.Origin = Origin;
            target.Target = Target;
        }

        /// <inheritdoc/>
        internal override void Release()
        {
            Origin = default;
            Target = default;
            base.Release();
        }
    }
}
