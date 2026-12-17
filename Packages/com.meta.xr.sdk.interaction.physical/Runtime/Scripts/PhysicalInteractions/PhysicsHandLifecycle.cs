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
using Meta.XR.Interaction.Input;
using Oculus.Interaction;
using UnityEngine;
using HandJointId = Oculus.Interaction.Input.HandJointId;

namespace Meta.XR.Interaction.PhysicalInteractions
{
    /// <summary>
    /// Owns physics-hand initialization and ordered recovery from discontinuities.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public class PhysicsHandLifecycle : MonoBehaviour
    {
        /// <summary>
        /// Identifies a reseat request and allows its caller to cancel it while pending.
        /// </summary>
        public readonly struct ReseatRequest : IEquatable<ReseatRequest>
        {
            private readonly PhysicsHandLifecycle _lifecycle;
            private readonly ulong _requestId;

            internal ReseatRequest(PhysicsHandLifecycle lifecycle, ulong requestId)
            {
                _lifecycle = lifecycle;
                _requestId = requestId;
            }

            public bool IsPending => _lifecycle != null && _lifecycle._pendingRequest == this;

            public void Cancel()
            {
                if (_lifecycle != null)
                {
                    _lifecycle.CancelReseat(this);
                }
            }

            public bool Equals(ReseatRequest other)
            {
                return ReferenceEquals(_lifecycle, other._lifecycle) && _requestId == other._requestId;
            }

            public override bool Equals(object obj)
            {
                return obj is ReseatRequest request && Equals(request);
            }

            public override int GetHashCode()
            {
                return HashCode.Combine(_lifecycle, _requestId);
            }

            public static bool operator ==(ReseatRequest left, ReseatRequest right) => left.Equals(right);

            public static bool operator !=(ReseatRequest left, ReseatRequest right) => !left.Equals(right);
        }

        [SerializeField, Interface(typeof(IHand))]
        [Tooltip("The tracked hand used for acquisition and ordinary recovery.")]
        private UnityEngine.Object _trackedHand;
        private IHand TrackedHand { get; set; }

        [SerializeField, Interface(typeof(IHandJointTransforms))]
        [Tooltip("The physics-hand bone hierarchy seated during recovery.")]
        private UnityEngine.Object _jointTransforms;
        private IHandJointTransforms JointTransforms { get; set; }

        [SerializeField]
        [Tooltip("The articulation state cleared and teleported during recovery.")]
        private HandArticulationBodies _simulation;

        [SerializeField]
        [Tooltip("The physics-hand colliders gated during recovery.")]
        private HandBoneColliders _colliders;

        private HandData _reseatHandData;
        private bool _waitForClearPose;
        private IHand _reseatSource;
        private ReseatRequest? _pendingRequest;
        private ulong _nextRequestId;
        private bool _previouslyTracked;
        private bool _contactsEnabled = true;
        protected bool _started = false;

        public bool ReseatPending => _pendingRequest != null;

        public bool ContactsEnabled
        {
            get => _contactsEnabled;
            set
            {
                _contactsEnabled = value;
                ApplyColliderState();
            }
        }

        public event Action<ReseatRequest> WhenReseatCompleted = delegate { };

        protected virtual void Awake()
        {
            if (TrackedHand == null)
            {
                TrackedHand = _trackedHand as IHand;
            }

            if (JointTransforms == null)
            {
                JointTransforms = _jointTransforms as IHandJointTransforms;
            }
        }

        protected virtual void Start()
        {
            this.BeginStart(ref _started);
            this.AssertField(TrackedHand, nameof(_trackedHand));
            this.AssertField(JointTransforms, nameof(_jointTransforms));
            this.AssertField(_simulation, nameof(_simulation));
            this.AssertField(_colliders, nameof(_colliders));
            this.EndStart(ref _started);
        }

        protected virtual void OnEnable()
        {
            if (_started)
            {
                Subscribe();
                HandleTrackedHandUpdated();
            }
        }

        protected virtual void OnDisable()
        {
            if (_started)
            {
                Unsubscribe();
                _previouslyTracked = false;
                _pendingRequest = null;
                _reseatSource = null;
                ApplyColliderState();
            }
        }

        protected virtual void LateUpdate()
        {
            if (!_waitForClearPose)
            {
                CompletePendingReseat();
            }
        }

        protected virtual void FixedUpdate()
        {
            if (_waitForClearPose)
            {
                CompletePendingReseat();
            }
        }

        private void CompletePendingReseat()
        {
            if (!ReseatPending || !TryCompleteReseat())
            {
                return;
            }

            ReseatRequest completedRequest = _pendingRequest.Value;
            _pendingRequest = null;
            _reseatSource = null;
            ApplyColliderState();
            WhenReseatCompleted(completedRequest);
        }

        /// <summary>
        /// Requests recovery in LateUpdate using the source hand's latest valid pose.
        /// </summary>
        /// <remarks>
        /// Returns null if a reseat is already pending or the source pose is unavailable.
        /// </remarks>
        public ReseatRequest? RequestReseat(IHand sourceHand)
        {
            return RequestReseat(sourceHand, false);
        }

        /// <summary>
        /// Follows the source hand until its pose is clear, then reseats joint anchors in FixedUpdate.
        /// </summary>
        /// <remarks>
        /// Replaces a pending ordinary reseat. Returns null if a collision-clear reseat is already
        /// pending or the source pose is unavailable.
        /// </remarks>
        public ReseatRequest? RequestReseatWhenClear(IHand sourceHand)
        {
            return RequestReseat(sourceHand, true);
        }

        private ReseatRequest? RequestReseat(IHand sourceHand, bool waitForClearPose)
        {
            if (ReseatPending && (!waitForClearPose || _waitForClearPose))
            {
                return null;
            }

            if (sourceHand == null || !sourceHand.HasSkeleton() || sourceHand.TrackingSpace == null ||
                !sourceHand.TryGetJointPoseInTrackingSpace(HandJointId.HandWristRoot, out _))
            {
                return null;
            }

            _waitForClearPose = waitForClearPose;
            _reseatSource = sourceHand;
            _pendingRequest = new ReseatRequest(this, checked(++_nextRequestId));
            ApplyColliderState();
            return _pendingRequest;
        }

        private void CancelReseat(ReseatRequest request)
        {
            if (_pendingRequest == request)
            {
                _pendingRequest = null;
                _reseatSource = null;
                ApplyColliderState();
            }
        }

        private void ApplyColliderState()
        {
            if (_colliders != null)
            {
                _colliders.CollidersEnabled = _contactsEnabled && !ReseatPending;
            }
        }

        private bool TryCompleteReseat()
        {
            IHand sourceHand = _reseatSource;
            if (sourceHand == null || !sourceHand.HasSkeleton())
            {
                return false;
            }

            Transform trackingSpace = sourceHand.TrackingSpace;
            if (trackingSpace == null)
            {
                return false;
            }
            Matrix4x4 trackingToWorld = trackingSpace.localToWorldMatrix;
            Quaternion trackingRotation = trackingSpace.rotation;

            HandData sourceData = sourceHand.HandData;
            if (_reseatHandData == null)
            {
                _reseatHandData = new HandData(sourceData.Handedness);
            }
            _reseatHandData.CopyFrom(sourceData);
            if (!_reseatHandData.TryGetJointPoseInTrackingSpace(
                    HandJointId.HandWristRoot, out Pose wristPose))
            {
                return false;
            }
            Pose worldWrist = HandBonePoseWriter.ToWorldPose(wristPose, trackingToWorld, trackingRotation);

            if (_waitForClearPose)
            {
                _reseatHandData.SetJointSpace(JointSpace.ParentSpace);
                if (!_colliders.IsPoseClear(_reseatHandData, trackingToWorld, trackingRotation))
                {
                    return false;
                }
                if (!_simulation.SetJointAnchors(_reseatHandData))
                {
                    return false;
                }
            }
            else
            {
                HandBonePoseWriter.Write(_reseatHandData, JointTransforms, HandJointMask.All,
                    trackingToWorld, trackingRotation);
            }

            return _simulation.TeleportRoot(worldWrist) && _simulation.ClearSimulationState();
        }

        private void HandleTrackedHandUpdated()
        {
            bool tracked = TrackedHand != null && TrackedHand.HasSkeleton();
            if (!_previouslyTracked && tracked && !ReseatPending)
            {
                RequestReseat(TrackedHand);
            }
            _previouslyTracked = tracked;
        }

        private void Subscribe()
        {
            if (TrackedHand != null)
            {
                TrackedHand.WhenHandUpdated += HandleTrackedHandUpdated;
            }
        }

        private void Unsubscribe()
        {
            if (TrackedHand != null)
            {
                TrackedHand.WhenHandUpdated -= HandleTrackedHandUpdated;
            }
        }

        #region Inject

        public void InjectAllPhysicsHandLifecycle(IHand trackedHand,
            IHandJointTransforms jointTransforms, HandArticulationBodies simulation,
            HandBoneColliders colliders)
        {
            InjectTrackedHand(trackedHand);
            InjectJointTransforms(jointTransforms);
            InjectSimulation(simulation);
            InjectColliders(colliders);
        }

        public void InjectTrackedHand(IHand trackedHand)
        {
            if (_started && isActiveAndEnabled)
            {
                Unsubscribe();
            }

            _trackedHand = trackedHand as UnityEngine.Object;
            TrackedHand = trackedHand;
            _previouslyTracked = false;

            if (_started && isActiveAndEnabled)
            {
                Subscribe();
                HandleTrackedHandUpdated();
            }
        }

        public void InjectJointTransforms(IHandJointTransforms jointTransforms)
        {
            _jointTransforms = jointTransforms as UnityEngine.Object;
            JointTransforms = jointTransforms;
        }

        public void InjectSimulation(HandArticulationBodies simulation)
        {
            _simulation = simulation;
        }

        public void InjectColliders(HandBoneColliders colliders)
        {
            _colliders = colliders;
            ApplyColliderState();
        }

        #endregion
    }
}
