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
    /// Rotation helpers for <see cref="Quaternion"/>.
    /// </summary>
    public static class QuaternionExtensions
    {
        /// <summary>
        /// The angular velocity, in rad/s, that carries <paramref name="source"/> onto
        /// <paramref name="target"/> over <paramref name="deltaTime"/>, as an axis-angle vector
        /// (axis scaled by angular speed).
        /// </summary>
        /// <remarks>
        /// Always takes the shortest arc. Pass a <paramref name="deltaTime"/> of 1 to get the plain
        /// rotation delta in radians, which is what a PD controller wants as its rotation error.
        /// Returns zero for a non-positive delta time or a rotation with no meaningful axis, rather
        /// than dividing by zero or propagating the infinite axis <see cref="Quaternion.ToAngleAxis"/>
        /// produces for the identity rotation.
        /// </remarks>
        public static Vector3 AngularVelocityTo(this Quaternion source, Quaternion target,
            float deltaTime)
        {
            if (deltaTime <= Mathf.Epsilon)
            {
                return Vector3.zero;
            }

            Quaternion delta = target * Quaternion.Inverse(source);
            delta.ToAngleAxis(out float degrees, out Vector3 axis);

            if (float.IsInfinity(axis.x) || axis == Vector3.zero || Mathf.Approximately(degrees, 0f))
            {
                return Vector3.zero;
            }

            // ToAngleAxis reports [0, 360); past a half turn the short way round is the negative
            // of the long way, so fold the angle into (-180, 180] before scaling. Exactly 180 is
            // left positive: at a half turn either sign is an equally valid shortest arc.
            degrees %= 360f;
            if (degrees > 180f)
            {
                degrees -= 360f;
            }

            return axis * (degrees * Mathf.Deg2Rad / deltaTime);
        }
    }
}
