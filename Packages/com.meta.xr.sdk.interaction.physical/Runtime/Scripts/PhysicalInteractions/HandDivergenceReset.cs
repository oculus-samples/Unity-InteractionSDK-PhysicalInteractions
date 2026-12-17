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
using IHand = Meta.XR.Interaction.Input.IHand;

namespace Meta.XR.Interaction.PhysicalInteractions
{
    /// <summary>
    /// Which parts of the divergence measurement <see cref="HandDivergenceReset"/> draws.
    /// </summary>
    [Flags]
    public enum DivergenceResetDebugFlags
    {
        None = 0,

        /// <summary>Mark the simulated and tracked wrists.</summary>
        Points = 1 << 0,

        /// <summary>Join them with a line that thickens as divergence approaches the threshold.</summary>
        Distance = 1 << 1,

        /// <summary>Mark the frames on which a reset fired.</summary>
        Reset = 1 << 2,

        All = Points | Distance | Reset,
    }

    /// <summary>
    /// Bit tests for <see cref="DivergenceResetDebugFlags"/>.
    /// </summary>
    public static class DivergenceResetDebugFlagsExtensions
    {
        /// <summary>
        /// Whether every bit of <paramref name="flag"/> is set, without the boxing
        /// <see cref="Enum.HasFlag"/> performs.
        /// </summary>
        public static bool HasFlagNoAlloc(this DivergenceResetDebugFlags value,
            DivergenceResetDebugFlags flag) => ((int)value & (int)flag) == (int)flag;
    }

    /// <summary>
    /// Watches how far a simulated hand has drifted from the tracked one and requests recovery once the
    /// gap is too wide to close on its own.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A physics hand is meant to diverge — that is what being stopped by the world looks like.
    /// What it must not do is stay diverged: pushed inside geometry, held by something heavy, or
    /// jumped away by a teleport, it can reach a state PD forces will not recover from. Past
    /// <see cref="_worldDivergenceDistance"/> this asks the physics-hand lifecycle to reseat the
    /// hand from a snapshot of tracking.
    /// </para>
    /// <para>
    /// Divergence is measured at the wrist, the root the rest of the skeleton hangs from.
    /// </para>
    /// </remarks>
    public class HandDivergenceReset : MonoBehaviour
    {
        [SerializeField, Interface(typeof(IHand))]
        [Tooltip("The simulated hand whose divergence is measured.")]
        private UnityEngine.Object _simulatedHand;
        private IHand SimulatedHand { get; set; }

        [SerializeField, Interface(typeof(IHand))]
        [Tooltip("The tracked hand to measure against. A pure tracking hand, with no physics on it.")]
        private UnityEngine.Object _trackingHand;

        /// <summary>
        /// The tracked hand divergence is measured against.
        /// </summary>
        public IHand TrackingHand { get; private set; }

        [SerializeField]
        [Tooltip("The lifecycle asked to recover when divergence exceeds the threshold.")]
        private PhysicsHandLifecycle _lifecycle;

        [Header("Divergence Threshold")]
        [SerializeField, Min(0f)]
        [Tooltip("How far the simulated wrist may drift from the tracked one, in meters, before a reset.")]
        private float _worldDivergenceDistance = 0.3f;

        [Header("Debug Visualization")]
        [SerializeField, Optional]
        [Tooltip("What to draw. Requires a DebugDraw in the scene.")]
        private DivergenceResetDebugFlags _debugFlags = DivergenceResetDebugFlags.None;

        private const float DebugPointRadius = 0.005f;
        private const float DebugResetRadius = 0.015f;
        private const float DebugLineThickness = 0.01f;

        private bool _resetThisFrame;
        protected bool _started = false;

        protected virtual void Awake()
        {
            if (SimulatedHand == null)
            {
                SimulatedHand = _simulatedHand as IHand;
            }

            if (TrackingHand == null)
            {
                TrackingHand = _trackingHand as IHand;
            }
        }

        protected virtual void Start()
        {
            this.BeginStart(ref _started);
            this.AssertField(SimulatedHand, nameof(_simulatedHand));
            this.AssertField(TrackingHand, nameof(_trackingHand));
            this.AssertField(_lifecycle, nameof(_lifecycle));
            this.EndStart(ref _started);
        }

        protected virtual void OnEnable()
        {
            if (_started)
            {
                SimulatedHand.WhenHandUpdated += HandleSimulatedHandUpdated;
                HandleSimulatedHandUpdated();
            }
        }

        protected virtual void OnDisable()
        {
            if (_started)
            {
                SimulatedHand.WhenHandUpdated -= HandleSimulatedHandUpdated;
            }
        }

        private void HandleSimulatedHandUpdated()
        {
            if (TryGetWristDivergence(out _, out _, out float distance) &&
                distance > _worldDivergenceDistance)
            {
                _resetThisFrame = _lifecycle.RequestReseat(TrackingHand) != null;
            }
        }

        protected virtual void Update()
        {
            if (_debugFlags != DivergenceResetDebugFlags.None &&
                TryGetWristDivergence(out Vector3 simulated, out Vector3 tracked, out float distance))
            {
                if (_debugFlags.HasFlagNoAlloc(DivergenceResetDebugFlags.Points))
                {
                    DebugDraw.Instance.DrawSphere(simulated, DebugPointRadius, Color.magenta);
                    DebugDraw.Instance.DrawSphere(tracked, DebugPointRadius, Color.cyan);
                }

                if (_debugFlags.HasFlagNoAlloc(DivergenceResetDebugFlags.Distance))
                {
                    float thickness = DebugLineThickness * distance / _worldDivergenceDistance;
                    DebugDraw.Instance.DrawLine(simulated, tracked, thickness, Color.yellow);
                }

                if (_resetThisFrame && _debugFlags.HasFlagNoAlloc(DivergenceResetDebugFlags.Reset))
                {
                    DebugDraw.Instance.DrawSphere(tracked, DebugResetRadius, Color.green);
                }
            }

            _resetThisFrame = false;
        }

        /// <summary>
        /// How far apart the two wrists are, in world space, when both hands report one.
        /// </summary>
        private bool TryGetWristDivergence(out Vector3 simulated, out Vector3 tracked, out float distance)
        {
            simulated = default;
            tracked = default;
            distance = 0f;

            if (SimulatedHand.HandData == null || TrackingHand.HandData == null)
            {
                return false;
            }

            if (!SimulatedHand.TryGetJointPoseInTrackingSpace(
                    HandJointId.HandWristRoot, out Pose simulatedPose) ||
                !TrackingHand.TryGetJointPoseInTrackingSpace(
                    HandJointId.HandWristRoot, out Pose trackedPose))
            {
                return false;
            }

            simulated = SimulatedHand.TrackingSpace.TransformPoint(simulatedPose.position);
            tracked = TrackingHand.TrackingSpace.TransformPoint(trackedPose.position);
            distance = Vector3.Distance(simulated, tracked);
            return true;
        }

        #region Inject

        public void InjectAllHandDivergenceReset(IHand simulatedHand, IHand trackingHand,
            PhysicsHandLifecycle lifecycle, float worldDivergenceDistance)
        {
            InjectSimulatedHand(simulatedHand);
            InjectTrackingHand(trackingHand);
            InjectLifecycle(lifecycle);
            InjectWorldDivergenceDistance(worldDivergenceDistance);
        }

        public void InjectSimulatedHand(IHand hand)
        {
            if (_started && isActiveAndEnabled && SimulatedHand != null)
            {
                SimulatedHand.WhenHandUpdated -= HandleSimulatedHandUpdated;
            }

            _simulatedHand = hand as UnityEngine.Object;
            SimulatedHand = hand;

            if (_started && isActiveAndEnabled && SimulatedHand != null)
            {
                SimulatedHand.WhenHandUpdated += HandleSimulatedHandUpdated;
                HandleSimulatedHandUpdated();
            }
        }

        public void InjectTrackingHand(IHand hand)
        {
            _trackingHand = hand as UnityEngine.Object;
            TrackingHand = hand;
        }

        public void InjectLifecycle(PhysicsHandLifecycle lifecycle)
        {
            _lifecycle = lifecycle;
        }

        public void InjectWorldDivergenceDistance(float worldDivergenceDistance)
        {
            _worldDivergenceDistance = worldDivergenceDistance;
        }

        public void InjectOptionalDebugFlags(DivergenceResetDebugFlags debugFlags)
        {
            _debugFlags = debugFlags;
        }

        #endregion
    }
}
