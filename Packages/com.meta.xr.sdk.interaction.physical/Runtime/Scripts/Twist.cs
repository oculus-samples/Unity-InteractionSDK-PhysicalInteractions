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
using UnityEngine;

namespace Meta.XR.Interaction
{
    /// <summary>
    /// Represents a spatial velocity (linear and angular) in 3D space.
    /// The velocity analog of <see cref="Pose"/>, combining linear velocity (m/s)
    /// and angular velocity (rad/s).
    /// </summary>
    [Serializable]
    public struct Twist : IEquatable<Twist>
    {
        /// <summary>
        /// Linear velocity component in m/s.
        /// </summary>
        public Vector3 velocity;

        /// <summary>
        /// Angular velocity component in rad/s.
        /// </summary>
        public Vector3 angularVelocity;

        public Twist(Vector3 velocity, Vector3 angularVelocity)
        {
            this.velocity = velocity;
            this.angularVelocity = angularVelocity;
        }

        public static Twist zero => new Twist(Vector3.zero, Vector3.zero);

        public static Twist LerpUnclamped(Twist a, Twist b, float t)
        {
            return new Twist(
                Vector3.LerpUnclamped(a.velocity, b.velocity, t),
                Vector3.LerpUnclamped(a.angularVelocity, b.angularVelocity, t));
        }

        public override bool Equals(object obj) => obj is Twist other && Equals(other);

        public bool Equals(Twist other) =>
            velocity.Equals(other.velocity) && angularVelocity.Equals(other.angularVelocity);

        public override int GetHashCode() => HashCode.Combine(velocity, angularVelocity);

        public static bool operator ==(Twist left, Twist right) => left.Equals(right);
        public static bool operator !=(Twist left, Twist right) => !left.Equals(right);

        public static Twist operator +(Twist left, Twist right) =>
            new Twist(left.velocity + right.velocity, left.angularVelocity + right.angularVelocity);

        public static Twist operator -(Twist left, Twist right) =>
            new Twist(left.velocity - right.velocity, left.angularVelocity - right.angularVelocity);

        public static Twist operator *(Twist twist, float scalar) =>
            new Twist(twist.velocity * scalar, twist.angularVelocity * scalar);

        public static Twist operator *(float scalar, Twist twist) =>
            new Twist(twist.velocity * scalar, twist.angularVelocity * scalar);

        public static Twist operator /(Twist twist, float scalar) =>
            new Twist(twist.velocity / scalar, twist.angularVelocity / scalar);

        /// <summary>
        /// Rotates both velocity components by a quaternion.
        /// </summary>
        public static Twist operator *(Quaternion rotation, Twist twist) =>
            new Twist(rotation * twist.velocity, rotation * twist.angularVelocity);

        public override string ToString() =>
            $"Twist(velocity: {velocity}, angularVelocity: {angularVelocity})";
    }
}
