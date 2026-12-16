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

using Oculus.Interaction;
using UnityEngine;

namespace Meta.XR.Interaction.Pointing
{
    /// <summary>
    /// Draws a <see cref="PokeInteraction"/>'s recoil transition point (yellow) and poke depth point
    /// (red) on its surface.
    /// </summary>
    internal class PokeInteractionDebugVisuals
    {
        private float _transitionThreshold;

        /// <param name="poke">The poke interaction, already ticked this frame.</param>
        /// <param name="actual">The poke origin, in <paramref name="space"/>.</param>
        /// <param name="radius">The poke radius.</param>
        /// <param name="space">The space of the poke interaction's positions.</param>
        public void Draw(PokeInteraction poke, Vector3 actual, float radius, Transform space)
        {
            // The threshold is pushed to float.MaxValue while recoiled, so keep the last real value.
            float transitionThreshold = poke.RecoilTransitionThreshold;
            if (transitionThreshold <= 100f)
            {
                _transitionThreshold = transitionThreshold;
            }

            Vector3 surfaceNormal = poke.PinnedNormal;
            Vector3 surfacePosition = poke.PinnedPosition - surfaceNormal * radius;
            Vector3 invNormal = -surfaceNormal;
            Vector3 transitionPos = surfacePosition + invNormal * _transitionThreshold;
            Vector3 depthPoint = surfacePosition + Vector3.Project(actual, invNormal) - surfaceNormal * radius;

            DebugGizmos.LineWidth = 0.005f;
            DebugGizmos.Color = Color.yellow;
            DebugGizmos.DrawPoint(space.TransformPointUnscaled(transitionPos));
            DebugGizmos.Color = Color.red;
            DebugGizmos.DrawPoint(space.TransformPointUnscaled(depthPoint));
        }
    }
}
