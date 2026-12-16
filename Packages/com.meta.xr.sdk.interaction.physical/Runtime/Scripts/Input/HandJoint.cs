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
using Oculus.Interaction.Input;
namespace Meta.XR.Interaction.Input
{
    /// <summary>
    /// Per-joint data bundling pose, velocity, and radius with per-field validity flags.
    /// </summary>
    [Serializable]
    public struct HandJoint : IEquatable<HandJoint>
    {
        [Flags]
        public enum HandJointFlags
        {
            None = 0,
            HasPose = 1 << 0,
            HasTwist = 1 << 1,
            HasRadius = 1 << 2,
        }

        [SerializeField] HandJointId _id;
        [SerializeField] HandJointFlags _flags;
        [SerializeField] Pose _pose;
        [SerializeField] Twist _twist;
        [SerializeField] float _radius;

        public HandJoint(HandJointId id, Pose? pose = null, float? radius = null)
        {
            _id = id;
            _flags = HandJointFlags.None;
            _pose = UnityEngine.Pose.identity;
            _twist = default(Twist);
            _radius = 0f;
            Pose = pose;
            Radius = radius;
        }

        public HandJointId Id => _id;

        public bool HasPose
        {
            get => (_flags & HandJointFlags.HasPose) != 0;
            private set => _flags = value ? _flags | HandJointFlags.HasPose : _flags & ~HandJointFlags.HasPose;
        }

        public bool HasTwist
        {
            get => (_flags & HandJointFlags.HasTwist) != 0;
            private set => _flags = value ? _flags | HandJointFlags.HasTwist : _flags & ~HandJointFlags.HasTwist;
        }

        public bool HasRadius
        {
            get => (_flags & HandJointFlags.HasRadius) != 0;
            private set => _flags = value ? _flags | HandJointFlags.HasRadius : _flags & ~HandJointFlags.HasRadius;
        }

        public Pose? Pose
        {
            get => HasPose ? _pose : null;
            set
            {
                HasPose = value.HasValue;
                _pose = value ?? UnityEngine.Pose.identity;
            }
        }

        public Twist? Twist
        {
            get => HasTwist ? _twist : null;
            set
            {
                HasTwist = value.HasValue;
                _twist = value ?? default(Twist);
            }
        }

        public float? Radius
        {
            get => HasRadius ? _radius : null;
            set
            {
                HasRadius = value.HasValue;
                _radius = value ?? 0f;
            }
        }

        public void SetPose(in Pose pose)
        {
            HasPose = true;
            _pose = pose;
        }

        public void SetTwist(in Twist twist)
        {
            HasTwist = true;
            _twist = twist;
        }

        public static HandJoint LerpUnclamped(in HandJoint a, in HandJoint b, float t)
        {
            Debug.Assert(a.Id == b.Id);
            var result = new HandJoint(a.Id);

            if (a.HasPose || b.HasPose)
            {
                var poseA = a.HasPose ? a._pose : UnityEngine.Pose.identity;
                var poseB = b.HasPose ? b._pose : UnityEngine.Pose.identity;
                result.SetPose(new Pose(
                    Vector3.LerpUnclamped(poseA.position, poseB.position, t),
                    Quaternion.SlerpUnclamped(poseA.rotation, poseB.rotation, t)));
            }

            if (a.HasRadius || b.HasRadius)
                result.Radius = Mathf.LerpUnclamped(a._radius, b._radius, t);

            if (a.HasTwist || b.HasTwist)
            {
                var twistA = a.HasTwist ? a._twist : default(Twist);
                var twistB = b.HasTwist ? b._twist : default(Twist);
                result.SetTwist(Meta.XR.Interaction.Twist.LerpUnclamped(twistA, twistB, t));
            }

            return result;
        }

        public bool Equals(HandJoint other) =>
            _id == other._id && _pose.Equals(other._pose) &&
            _radius.Equals(other._radius) && _flags == other._flags;

        public override bool Equals(object obj) => obj is HandJoint other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(_id, _pose, _radius);
        public override string ToString() => $"[{Id}] Pose: {Pose} | Radius: {Radius} | Twist: {Twist}";

        public static bool operator ==(HandJoint lhs, HandJoint rhs) => lhs.Equals(rhs);
        public static bool operator !=(HandJoint lhs, HandJoint rhs) => !lhs.Equals(rhs);

    }
}
