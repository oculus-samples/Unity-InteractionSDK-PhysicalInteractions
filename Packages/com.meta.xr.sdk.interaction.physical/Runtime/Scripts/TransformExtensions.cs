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
using PoseUtils = Oculus.Interaction.PoseUtils;

namespace Meta.XR.Interaction
{
    /// <summary>
    /// Pose and velocity helpers for <see cref="Transform"/>, following Unity's own transform
    /// semantics.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Positions are affected by the transform's scale; rotations and twists are not. A twist is a
    /// pair of directions, so it follows <see cref="Transform.TransformDirection(Vector3)"/>: a
    /// scaled tracking space scales the hand expressed within it, but not how fast it is moving.
    /// </para>
    /// <para>
    /// The twist pair is why this class exists — nothing else offers one. The pose pair forwards to
    /// <see cref="PoseUtils"/>, which already has the same scale-aware conversions under names that
    /// do not read like the transform methods they mirror.
    /// </para>
    /// </remarks>
    public static class TransformExtensions
    {
        /// <summary>
        /// Rotates <paramref name="localRotation"/> from <paramref name="transform"/>'s local space
        /// into world space. The rotational equivalent of
        /// <see cref="Transform.TransformPoint(Vector3)"/>.
        /// </summary>
        public static Quaternion TransformRotation(this Transform transform, Quaternion localRotation)
        {
            return transform.rotation * localRotation;
        }

        /// <summary>
        /// Rotates <paramref name="worldRotation"/> from world space into
        /// <paramref name="transform"/>'s local space.
        /// </summary>
        public static Quaternion InverseTransformRotation(this Transform transform, Quaternion worldRotation)
        {
            return Quaternion.Inverse(transform.rotation) * worldRotation;
        }

        /// <summary>
        /// Transforms <paramref name="localPose"/> from <paramref name="transform"/>'s local space
        /// into world space, scale included.
        /// </summary>
        public static Pose TransformPose(this Transform transform, in Pose localPose)
        {
            return PoseUtils.GlobalPoseScaled(transform, localPose);
        }

        /// <summary>
        /// Transforms <paramref name="worldPose"/> from world space into
        /// <paramref name="transform"/>'s local space, scale included.
        /// </summary>
        public static Pose InverseTransformPose(this Transform transform, in Pose worldPose)
        {
            return PoseUtils.DeltaScaled(transform, worldPose);
        }

        /// <summary>
        /// Reinterprets a <see cref="Twist"/> expressed in this transform's space as one in world
        /// space.
        /// </summary>
        /// <remarks>
        /// Both components are directions, so this is a rotation rather than a full transform: a
        /// change of frame moves where a body is, not how fast it is going. The counterpart to
        /// <see cref="Transform.TransformDirection(Vector3)"/> for velocities.
        /// </remarks>
        public static Twist TransformTwist(this Transform transform, in Twist localTwist) =>
            new Twist(
                transform.TransformDirection(localTwist.velocity),
                transform.TransformDirection(localTwist.angularVelocity));

        /// <summary>
        /// Reinterprets a world-space <see cref="Twist"/> as one in this transform's space.
        /// </summary>
        public static Twist InverseTransformTwist(this Transform transform, in Twist worldTwist) =>
            new Twist(
                transform.InverseTransformDirection(worldTwist.velocity),
                transform.InverseTransformDirection(worldTwist.angularVelocity));
    }
}
