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

namespace Meta.XR.Interaction.PhysicalInteractions
{
    /// <summary>
    /// Component-wise helpers for <see cref="Vector3"/> used by the PD controller.
    /// </summary>
    public static class Vector3Extensions
    {
        /// <summary>
        /// Component-wise absolute value.
        /// </summary>
        public static Vector3 Abs(this Vector3 vector) =>
            new Vector3(Mathf.Abs(vector.x), Mathf.Abs(vector.y), Mathf.Abs(vector.z));

        /// <summary>
        /// Component-wise clamp between <paramref name="min"/> and <paramref name="max"/>.
        /// </summary>
        public static Vector3 Clamped(this Vector3 vector, Vector3 min, Vector3 max) =>
            new Vector3(
                Mathf.Clamp(vector.x, min.x, max.x),
                Mathf.Clamp(vector.y, min.y, max.y),
                Mathf.Clamp(vector.z, min.z, max.z));

        /// <summary>
        /// Component-wise division that yields 0 for any component whose divisor is zero, and for
        /// any component that would otherwise come out NaN.
        /// </summary>
        /// <remarks>
        /// The zero result is deliberate and load-bearing for <see cref="PDController"/>: it divides
        /// an eased value by the fraction that produced it, so an axis with no error must contribute
        /// nothing. Returning 1 or the numerator instead would quietly change the controller's gain.
        /// </remarks>
        public static Vector3 SafeDivide(this Vector3 value, Vector3 divisor) =>
            new Vector3(
                SafeDivideComponent(value.x, divisor.x),
                SafeDivideComponent(value.y, divisor.y),
                SafeDivideComponent(value.z, divisor.z));

        private static float SafeDivideComponent(float value, float divisor)
        {
            if (Mathf.Approximately(divisor, 0f))
            {
                return 0f;
            }

            float result = value / divisor;
            return float.IsNaN(result) ? 0f : result;
        }
    }
}
