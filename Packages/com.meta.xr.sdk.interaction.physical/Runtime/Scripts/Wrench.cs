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
    /// A force and a torque acting at a point — the force analog of <see cref="Pose"/>, and the
    /// dual of <see cref="Twist"/>: where a twist describes motion, a wrench describes what causes
    /// or resists it.
    /// </summary>
    /// <remarks>
    /// The same struct doubles as an acceleration pair (m/s² and rad/s²) — the maths is identical
    /// and only the interpretation differs. Controllers that output for
    /// <see cref="ForceMode.Acceleration"/> use it that way; <see cref="ToStringAccel"/> labels it
    /// accordingly.
    /// </remarks>
    [Serializable]
    public struct Wrench : IEquatable<Wrench>
    {
        /// <summary>
        /// Force component in Newtons (N).
        /// </summary>
        [Tooltip("Force component in Newtons (N)")]
        public Vector3 force;

        /// <summary>
        /// Torque component in Newton-metres (N·m).
        /// </summary>
        [Tooltip("Torque component in Newton-metres (N·m)")]
        public Vector3 torque;

        public Wrench(Vector3 force, Vector3 torque)
        {
            this.force = force;
            this.torque = torque;
        }

        public static Wrench zero => new Wrench(Vector3.zero, Vector3.zero);

        /// <summary>
        /// A wrench with force but no torque.
        /// </summary>
        public static Wrench Force(Vector3 force) => new Wrench(force, Vector3.zero);

        /// <summary>
        /// A wrench with torque but no force.
        /// </summary>
        public static Wrench Torque(Vector3 torque) => new Wrench(Vector3.zero, torque);

        public float ForceMagnitude => force.magnitude;

        public float TorqueMagnitude => torque.magnitude;

        public static Wrench Lerp(Wrench a, Wrench b, float t) =>
            new Wrench(
                Vector3.Lerp(a.force, b.force, t),
                Vector3.Lerp(a.torque, b.torque, t));

        public static Wrench LerpUnclamped(Wrench a, Wrench b, float t) =>
            new Wrench(
                Vector3.LerpUnclamped(a.force, b.force, t),
                Vector3.LerpUnclamped(a.torque, b.torque, t));

        /// <summary>
        /// Scales force by force and torque by torque, component-wise. Useful for weighting the
        /// linear and angular parts of a controller's output independently.
        /// </summary>
        public Wrench Scale(Wrench other) =>
            new Wrench(
                Vector3.Scale(force, other.force),
                Vector3.Scale(torque, other.torque));

        /// <summary>
        /// Clamps the force and torque magnitudes independently, preserving both directions.
        /// </summary>
        public Wrench ClampMagnitudes(float maxForceMagnitude, float maxTorqueMagnitude) =>
            new Wrench(
                Vector3.ClampMagnitude(force, maxForceMagnitude),
                Vector3.ClampMagnitude(torque, maxTorqueMagnitude));

        /// <summary>
        /// Rotates both components into another frame.
        /// </summary>
        public Wrench GetTransformedBy(Quaternion rotation) =>
            new Wrench(rotation * force, rotation * torque);

        /// <summary>
        /// The equivalent wrench measured at a different point on the same rigid body, where
        /// <paramref name="offset"/> is the vector from the current point to the new one.
        /// </summary>
        /// <remarks>
        /// Force is the same everywhere on a rigid body; only the torque changes, by the moment
        /// arm: τ_new = τ − r × F, where r runs from the current point to the new one. The sign
        /// follows from τ_new = τ + (r_current − r_new) × F, and r_current − r_new is −r.
        /// </remarks>
        public Wrench AtOffset(Vector3 offset) =>
            new Wrench(force, torque - Vector3.Cross(offset, force));

        /// <summary>
        /// The mechanical power in Watts this wrench delivers to a body moving with
        /// <paramref name="twist"/> — positive when driving the motion, negative when resisting it.
        /// </summary>
        public float Power(Twist twist) =>
            Vector3.Dot(force, twist.velocity) + Vector3.Dot(torque, twist.angularVelocity);

        public override bool Equals(object obj) => obj is Wrench other && Equals(other);

        public bool Equals(Wrench other) =>
            force.Equals(other.force) && torque.Equals(other.torque);

        public override int GetHashCode() => HashCode.Combine(force, torque);

        public static bool operator ==(Wrench left, Wrench right) => left.Equals(right);

        public static bool operator !=(Wrench left, Wrench right) => !left.Equals(right);

        public static Wrench operator +(Wrench left, Wrench right) =>
            new Wrench(left.force + right.force, left.torque + right.torque);

        public static Wrench operator -(Wrench left, Wrench right) =>
            new Wrench(left.force - right.force, left.torque - right.torque);

        public static Wrench operator -(Wrench wrench) =>
            new Wrench(-wrench.force, -wrench.torque);

        public static Wrench operator *(Wrench wrench, float scalar) =>
            new Wrench(wrench.force * scalar, wrench.torque * scalar);

        public static Wrench operator *(float scalar, Wrench wrench) =>
            new Wrench(wrench.force * scalar, wrench.torque * scalar);

        public static Wrench operator /(Wrench wrench, float scalar) =>
            new Wrench(wrench.force / scalar, wrench.torque / scalar);

        public static Wrench operator *(Quaternion rotation, Wrench wrench) =>
            new Wrench(rotation * wrench.force, rotation * wrench.torque);

        public override string ToString() =>
            $"Wrench(force: {force} (mag={force.magnitude:F3}) N, " +
            $"torque: {torque} (mag={torque.magnitude:F3}) N·m)";

        /// <summary>
        /// Same values, labelled as an acceleration pair rather than force and torque.
        /// </summary>
        public string ToStringAccel() =>
            $"Wrench(accel: {force} (mag={force.magnitude:F3}) m/s², " +
            $"angAccel: {torque} (mag={torque.magnitude:F3}) rad/s²)";
    }
}
