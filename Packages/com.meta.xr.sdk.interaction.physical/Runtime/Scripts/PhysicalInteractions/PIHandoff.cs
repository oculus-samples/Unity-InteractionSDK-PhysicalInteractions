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

namespace Meta.XR.Interaction.PhysicalInteractions
{
    /// <summary>
    /// Makes the physical hand available after a safe handoff from kinematic interaction.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public class PIHandoff : MonoBehaviour, IHand
    {
        [SerializeField, Interface(typeof(IHand))]
        [Tooltip("The raw tracked hand used to reseat the physics simulation.")]
        private UnityEngine.Object _trackedHand;
        private IHand TrackedHand { get; set; }

        [SerializeField, Interface(typeof(IHand))]
        [Tooltip("The hand produced by the physics simulation.")]
        private UnityEngine.Object _physicalHand;
        private IHand PhysicalHand { get; set; }

        [SerializeField]
        [Tooltip("The lifecycle that prepares a collision-clear physical pose.")]
        private PhysicsHandLifecycle _physicalHandLifecycle;

        [SerializeField]
        [Tooltip("The driver whose forces are disabled during kinematic interaction.")]
        private HandJointPoseDriver _physicalHandDriver;

        [SerializeField, Interface(typeof(IActiveState))]
        [Tooltip("Active while the kinematic hand is hovering or selecting.")]
        private UnityEngine.Object _kinematicInteractionState;
        private IActiveState KinematicInteractionState { get; set; }

        private bool _active;
        private PhysicsHandLifecycle.ReseatRequest? _reseatRequest;
        private double _reseatFixedTime = double.PositiveInfinity;
        protected bool _started = false;

        public bool Active => _active;
        public Transform TrackingSpace => PhysicalHand?.TrackingSpace;
        public HandData HandData => _active ? PhysicalHand.HandData : null;
        public event Action WhenHandUpdated = delegate { };

        protected virtual void Awake()
        {
            if (TrackedHand == null)
            {
                TrackedHand = _trackedHand as IHand;
            }

            if (PhysicalHand == null)
            {
                PhysicalHand = _physicalHand as IHand;
            }

            if (KinematicInteractionState == null)
            {
                KinematicInteractionState = _kinematicInteractionState as IActiveState;
            }
        }

        protected virtual void Start()
        {
            this.BeginStart(ref _started);
            this.AssertField(TrackedHand, nameof(_trackedHand));
            this.AssertField(PhysicalHand, nameof(_physicalHand));
            this.AssertField(_physicalHandLifecycle, nameof(_physicalHandLifecycle));
            this.AssertField(_physicalHandDriver, nameof(_physicalHandDriver));
            this.AssertField(KinematicInteractionState, nameof(_kinematicInteractionState));
            SetSimulationActive(false);
            this.EndStart(ref _started);
        }

        protected virtual void OnEnable()
        {
            if (_started)
            {
                PhysicalHand.WhenHandUpdated += HandleHandUpdated;
                _physicalHandLifecycle.WhenReseatCompleted += HandleReseatCompleted;
                UpdateOwnership();
            }
        }

        protected virtual void OnDisable()
        {
            if (_started)
            {
                PhysicsHandLifecycle.ReseatRequest? request = _reseatRequest;
                _reseatRequest = null;
                SetSimulationActive(false);
                request?.Cancel();
                PhysicalHand.WhenHandUpdated -= HandleHandUpdated;
                _physicalHandLifecycle.WhenReseatCompleted -= HandleReseatCompleted;
            }
        }

        protected virtual void Update()
        {
            if (_started)
            {
                UpdateOwnership();
            }
        }

        private void UpdateOwnership()
        {
            if (KinematicInteractionState.Active)
            {
                if (_active || _reseatRequest.HasValue)
                {
                    PhysicsHandLifecycle.ReseatRequest? request = _reseatRequest;
                    _reseatRequest = null;
                    SetSimulationActive(false);
                    request?.Cancel();
                }

                return;
            }

            if (_reseatRequest.HasValue && double.IsPositiveInfinity(_reseatFixedTime) &&
                !_reseatRequest.Value.IsPending)
            {
                _reseatRequest = null;
            }

            if (!_active && !_reseatRequest.HasValue)
            {
                SetSimulationActive(false);
                _reseatFixedTime = double.PositiveInfinity;
                _reseatRequest = _physicalHandLifecycle.RequestReseatWhenClear(TrackedHand);
            }
        }

        private void HandleReseatCompleted(PhysicsHandLifecycle.ReseatRequest request)
        {
            if (KinematicInteractionState.Active || request != _reseatRequest)
            {
                return;
            }

            _reseatFixedTime = Time.fixedTimeAsDouble;
            _physicalHandDriver.ForcesEnabled = true;
            _physicalHandLifecycle.ContactsEnabled = true;
        }

        private void HandleHandUpdated()
        {
            if (_reseatRequest.HasValue && Time.fixedTimeAsDouble > _reseatFixedTime &&
                PhysicalHand.HasSkeleton())
            {
                _reseatRequest = null;
                SetSimulationActive(true);
                return;
            }

            if (_active)
            {
                WhenHandUpdated();
            }
        }

        private void SetSimulationActive(bool active)
        {
            bool changed = _active != active;
            _active = active;
            _physicalHandDriver.ForcesEnabled = active;
            _physicalHandLifecycle.ContactsEnabled = active;
            if (changed)
            {
                WhenHandUpdated();
            }
        }

        #region Inject

        public void InjectAllPIHandoff(IHand trackedHand, IHand physicalHand,
            PhysicsHandLifecycle physicalHandLifecycle, HandJointPoseDriver physicalHandDriver,
            IActiveState kinematicInteractionState)
        {
            InjectTrackedHand(trackedHand);
            InjectPhysicalHand(physicalHand);
            InjectPhysicalHandLifecycle(physicalHandLifecycle);
            InjectPhysicalHandDriver(physicalHandDriver);
            InjectKinematicInteractionState(kinematicInteractionState);
        }

        public void InjectTrackedHand(IHand trackedHand)
        {
            _trackedHand = trackedHand as UnityEngine.Object;
            TrackedHand = trackedHand;
        }

        public void InjectPhysicalHand(IHand physicalHand)
        {
            _physicalHand = physicalHand as UnityEngine.Object;
            PhysicalHand = physicalHand;
        }

        public void InjectPhysicalHandLifecycle(PhysicsHandLifecycle lifecycle)
        {
            _physicalHandLifecycle = lifecycle;
        }

        public void InjectPhysicalHandDriver(HandJointPoseDriver driver)
        {
            _physicalHandDriver = driver;
        }

        public void InjectKinematicInteractionState(IActiveState interactionState)
        {
            _kinematicInteractionState = interactionState as UnityEngine.Object;
            KinematicInteractionState = interactionState;
        }

        #endregion Inject
    }
}
