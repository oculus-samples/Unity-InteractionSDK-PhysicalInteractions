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
using System.Collections.Generic;
using Meta.XR.Interaction.Input;
using UnityEngine;
using HandJoint = Meta.XR.Interaction.Input.HandJoint;
using HandJointId = Oculus.Interaction.Input.HandJointId;

namespace Meta.XR.Interaction.PhysicalInteractions
{
    /// <summary>
    /// Physics properties for the <see cref="ArticulationBody"/> built on a single joint.
    /// </summary>
    [Serializable]
    public struct ArticulationBodyJointInfo
    {
        [SerializeField]
        [Tooltip("Mass of the joint, in kilograms.")]
        private float _mass;

        [SerializeField]
        [Tooltip("Uniform scale of the inertia tensor, controlling rotational resistance.")]
        private float _inertiaTensorFactor;

        [SerializeField]
        [Tooltip("How PhysX detects collisions for this body.")]
        private CollisionDetectionMode _collisionDetectionMode;

        [SerializeField]
        [Tooltip("The articulation joint type, e.g. Fixed, Revolute, Spherical.")]
        private ArticulationJointType _jointType;

        [SerializeField]
        [Tooltip("Twist limits about the local X axis, in degrees: X is the lower bound, Y the upper.")]
        private Vector2 _xLimit;

        [SerializeField]
        [Tooltip("Swing limits about the local Y axis, in degrees: X is the lower bound, Y the upper.")]
        private Vector2 _yLimit;

        [SerializeField]
        [Tooltip("Whether gravity acts on this body.")]
        private bool _useGravity;

        public ArticulationBodyJointInfo(float mass, float inertiaTensorFactor,
            CollisionDetectionMode collisionDetectionMode, ArticulationJointType jointType,
            Vector2 xLimit, Vector2 yLimit, bool useGravity)
        {
            _mass = mass;
            _inertiaTensorFactor = inertiaTensorFactor;
            _collisionDetectionMode = collisionDetectionMode;
            _jointType = jointType;
            _xLimit = xLimit;
            _yLimit = yLimit;
            _useGravity = useGravity;
        }

        /// <summary>Mass of the joint, in kilograms.</summary>
        public float Mass => _mass;

        /// <summary>Uniform scale of the inertia tensor, controlling rotational resistance.</summary>
        public float InertiaTensorFactor => _inertiaTensorFactor;

        /// <summary>How PhysX detects collisions for this body.</summary>
        public CollisionDetectionMode CollisionDetectionMode => _collisionDetectionMode;

        /// <summary>The articulation joint type, e.g. Fixed, Revolute, Spherical.</summary>
        public ArticulationJointType JointType => _jointType;

        /// <summary>Twist limits about the local X axis, in degrees: X lower bound, Y upper.</summary>
        public Vector2 XLimit => _xLimit;

        /// <summary>Swing limits about the local Y axis, in degrees: X lower bound, Y upper.</summary>
        public Vector2 YLimit => _yLimit;

        /// <summary>Whether gravity acts on this body.</summary>
        public bool UseGravity => _useGravity;
    }

    /// <summary>
    /// Builds an articulated skeleton by attaching an <see cref="ArticulationBody"/> to each mapped
    /// joint, and keeps each body's parent anchor aligned with the tracked pose.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This creates the physical hand but does not move it — <see cref="HandJointPoseDriver"/>
    /// drives the bodies toward the tracked pose, and PhysX does the rest.
    /// </para>
    /// <para>
    /// Anchors are read in <see cref="JointSpace.ParentSpace"/>, since an articulation joint is
    /// defined by where it sits relative to its parent.
    /// </para>
    /// </remarks>
    [DisallowMultipleComponent]
    public class HandArticulationBodies :
        HandProcessor<ArticulationBodyJointInfo, ArticulationBody>
    {
        /// <summary>Anchor drift below this, in meters, is not worth writing to PhysX.</summary>
        private const float AnchorPositionThreshold = 0.0001f;

        /// <summary>Anchor drift below this, in degrees, is not worth writing to PhysX.</summary>
        private const float AnchorRotationThreshold = 0.1f;

        /// <summary>World angular speed cap for every body, in radians per second.</summary>
        /// <remarks>
        /// Set here rather than left to <see cref="Physics.defaultMaxAngularSpeed"/>, whose stock
        /// value of 7 is far below what a tracked hand reaches. The cap is on <i>world</i> angular
        /// velocity, so wrist rotation alone consumes most of it and the fingers stop following.
        /// The gains a hand is authored with assume this value.
        /// </remarks>
        private const float MaxAngularVelocity = 50f;

        protected override JointSpace RequiredJointSpace => JointSpace.ParentSpace;

        // Reused across resets: ArticulationBody's joint accessors take a List and would otherwise
        // allocate one per body, per reset.
        private readonly List<float> _resetJointValues = new List<float>();

        // DisposeJoint is deliberately not overridden. The bodies belong to the bones rather than
        // to this component, and InitJoint re-adopts them, so destroying them on disable would
        // tear down the articulation hierarchy that the pose driver still holds references into.

        /// <summary>
        /// Sets the parent anchors that define the pose when joint coordinates are zero.
        /// </summary>
        public bool SetJointAnchors(HandData parentSpaceHandData)
        {
            if (parentSpaceHandData == null || parentSpaceHandData.JointSpace != JointSpace.ParentSpace ||
                _jointState == null || _jointInitialized == null)
            {
                return false;
            }

            bool foundRoot = false;
            for (int i = 0; i < _jointState.Length; i++)
            {
                if (!_jointInitialized[i])
                {
                    continue;
                }

                ArticulationBody body = _jointState[i];
                if (body == null)
                {
                    continue;
                }

                if (body.isRoot)
                {
                    foundRoot = true;
                    continue;
                }

                HandJointId jointId = (HandJointId)i;
                ref readonly HandJoint handJoint =
                    ref parentSpaceHandData.GetJointAsReadonlyReference(jointId);
                if (!handJoint.HasPose)
                {
                    return false;
                }

                Pose localPose = ParentAnchorOf(jointId, handJoint);
                body.parentAnchorPosition = localPose.position;
                body.parentAnchorRotation = localPose.rotation;
            }

            return foundRoot;
        }

        /// <summary>
        /// Clears articulation joint positions, velocities, forces, and root velocity.
        /// </summary>
        public bool ClearSimulationState()
        {
            if (_jointState == null || _jointInitialized == null)
            {
                return false;
            }

            bool foundRoot = false;
            for (int i = 0; i < _jointState.Length; i++)
            {
                if (!_jointInitialized[i])
                {
                    continue;
                }

                ArticulationBody body = _jointState[i];
                if (body == null)
                {
                    continue;
                }

                _resetJointValues.Clear();
                body.GetJointPositions(_resetJointValues);
                for (int j = 0; j < _resetJointValues.Count; j++)
                {
                    _resetJointValues[j] = 0f;
                }

                body.SetJointPositions(_resetJointValues);
                body.SetJointVelocities(_resetJointValues);
                body.SetJointForces(_resetJointValues);

                if (body.isRoot)
                {
                    foundRoot = true;
                    body.linearVelocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                }
            }

            return foundRoot;
        }

        public bool TeleportRoot(in Pose worldPose)
        {
            if (_jointState == null || _jointInitialized == null)
            {
                return false;
            }

            for (int i = 0; i < _jointState.Length; i++)
            {
                if (!_jointInitialized[i])
                {
                    continue;
                }

                ArticulationBody body = _jointState[i];
                if (body != null && body.isRoot)
                {
                    body.TeleportRoot(worldPose.position, worldPose.rotation);
                    return true;
                }
            }

            return false;
        }

        protected override ArticulationBody InitJoint(HandJointId jointId, Transform jointTransform,
            ArticulationBodyJointInfo jointInfo)
        {
            ref readonly HandJoint handJoint = ref HandData.GetJointAsReadonlyReference(jointId);
            if (!handJoint.HasPose)
            {
                return default;
            }

            return CreateArticulationBody(jointTransform, jointInfo, ParentAnchorOf(jointId, handJoint));
        }

        protected override ArticulationBody ProcessJoint(HandJointId jointId, Transform jointTransform,
            ArticulationBodyJointInfo jointInfo, ArticulationBody body)
        {
            ref readonly HandJoint handJoint = ref HandData.GetJointAsReadonlyReference(jointId);

            if (body == null)
            {
                // No pose when the joints were built, so this one was skipped. Build it now that a
                // pose has arrived: initialization runs once, and leaving the joint out would drop
                // it from the articulation for the rest of the session and mis-anchor its children.
                return handJoint.HasPose
                    ? CreateArticulationBody(jointTransform, jointInfo, ParentAnchorOf(jointId, handJoint))
                    : null;
            }

            if (handJoint.HasPose)
            {
                Pose localPose = ParentAnchorOf(jointId, handJoint);

                if (Vector3.Distance(body.parentAnchorPosition, localPose.position) > AnchorPositionThreshold)
                {
                    body.parentAnchorPosition = localPose.position;
                }

                if (Quaternion.Angle(body.parentAnchorRotation, localPose.rotation) > AnchorRotationThreshold)
                {
                    body.parentAnchorRotation = localPose.rotation;
                }

                body.SetDriveLimits(ArticulationDriveAxis.X, jointInfo.XLimit.x, jointInfo.XLimit.y);
                body.SetDriveLimits(ArticulationDriveAxis.Y, jointInfo.YLimit.x, jointInfo.YLimit.y);
            }

            return body;
        }

        /// <summary>
        /// Where a joint sits relative to its parent body.
        /// </summary>
        /// <remarks>
        /// The wrist is the articulation root, so it has no parent to be offset from. Its pose is
        /// also the one joint expressed in tracking space regardless of
        /// <see cref="HandData.JointSpace"/>, which would be the wrong frame to anchor against.
        /// </remarks>
        private static Pose ParentAnchorOf(HandJointId jointId, in HandJoint handJoint)
        {
            Pose pose = jointId == HandJointId.HandWristRoot ? Pose.identity : handJoint.Pose.Value;
            Quaternion rotation = pose.rotation;
            if (rotation.w < 0f)
            {
                pose.rotation = new Quaternion(-rotation.x, -rotation.y, -rotation.z, -rotation.w);
            }

            return pose;
        }

        private static ArticulationBody CreateArticulationBody(Transform jointTransform,
            ArticulationBodyJointInfo jointInfo, Pose localPose)
        {
            if (!jointTransform.TryGetComponent(out ArticulationBody body))
            {
                body = jointTransform.gameObject.AddComponent<ArticulationBody>();
            }

            body.mass = jointInfo.Mass;
            body.useGravity = jointInfo.UseGravity;
            body.jointType = jointInfo.JointType;
            body.matchAnchors = false;
            body.anchorPosition = Vector3.zero;
            body.anchorRotation = Quaternion.identity;
            body.parentAnchorPosition = localPose.position;
            body.parentAnchorRotation = localPose.rotation;
            body.automaticInertiaTensor = false;
            body.inertiaTensor = Vector3.one * jointInfo.InertiaTensorFactor;
            body.inertiaTensorRotation = Quaternion.identity;
            body.twistLock = ArticulationDofLock.LimitedMotion;
            body.swingYLock = ArticulationDofLock.LimitedMotion;
            body.swingZLock = ArticulationDofLock.LockedMotion;
            body.collisionDetectionMode = jointInfo.CollisionDetectionMode;
            body.maxAngularVelocity = MaxAngularVelocity;
            return body;
        }
    }
}
