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

namespace Meta.XR.Interaction.Pointing
{
    public delegate void GetClosestSurfacePoint(Vector3 point,
        out Vector3 position, out Vector3 normal);

    public class PokeInteraction
    {
        [Serializable]
        public class Settings
        {
            public int NumLimitingSteps;

            [Header("Position Pinning")]
            public bool EnablePositionPinning;
            public float PinDistance;
            public AnimationCurve PinCurve;

            // Pinning Resync
            public float ResyncDuration;
            public AnimationCurve ResyncCurve;

            [Header("Recoil Assist")]
            public bool EnableRecoilAssist;
            public float MaxRecoilAmount;
            public float EnterRecoilDistance;
            public float ExitRecoilDistance;

            [Header("Recoil Dynamic Decay")]
            public bool EnableDynamicDecay;
            public AnimationCurve DynamicDecayCurve;

            [Header("Recoil Velocity Expansion")]
            public bool EnableVelocityExpansion;
            public float VelExpansionMinSpeed;
            public float VelExpansionMaxSpeed;
            public float VelExpansionDistance;
            public float VelExpansionDecayRate;

            public bool EnableVelocityRetraction;
            public float VelRetractionMinSpeed;
            public float VelRetractionMaxSpeed;
            public float VelRetractionDistance;
            public float VelRetractionDecayRate;

            public Settings()
            {
                NumLimitingSteps = 3;

                EnablePositionPinning = true;
                PinCurve = AnimationCurve.EaseInOut(0, 0, 1, 1);
                PinDistance = 0.075f;

                EnableRecoilAssist = true;
                MaxRecoilAmount = 0.02f;
                EnterRecoilDistance = 0.02f;
                ExitRecoilDistance = 0.02f;

                EnableVelocityExpansion = true;
                VelExpansionMinSpeed = 0.4f;
                VelExpansionMaxSpeed = 1.4f;
                VelExpansionDistance = 0.055f;
                VelExpansionDecayRate = 0.125f;

                EnableVelocityRetraction = true;
                VelRetractionMinSpeed = 0.2f;
                VelRetractionMaxSpeed = 1.1f;
                VelRetractionDistance = 0.05f;
                VelRetractionDecayRate = 0.075f;

                EnableDynamicDecay = true;
                DynamicDecayCurve = new AnimationCurve(
                    new Keyframe(0f, 50f),
                    new Keyframe(0.9f, 0.5f, -47, -47));

                ResyncDuration = 0.2f;
                ResyncCurve = AnimationCurve.EaseInOut(0, 0, 1, 1);
            }
        }

        /// <summary>
        /// The touch point after surface logic computation
        /// </summary>
        public Vector3 Position { get; private set; }

        /// <summary>
        /// The surface normal at the touch point
        /// </summary>
        public Vector3 Normal { get; private set; }

        /// <summary>
        /// Is the surface logic in a recoil state
        /// </summary>
        public bool IsRecoiled { get; private set; }

        private readonly Limiting _limiting;
        private readonly SoftPinning _softPinning;
        private readonly RecoilAssist _recoil;
        private readonly Resync _resync;

        internal float RecoilTransitionThreshold => _recoil.TransitionThreshold;
        internal Vector3 PinnedPosition => _softPinning.Position;
        internal Vector3 PinnedNormal => _softPinning.Normal;

        private readonly GetClosestSurfacePoint _getClosestSurfacePoint;

        private Vector3 _initialTouchPoint;
        private Vector3 _initialTouchNormal;

        private bool _enablePositionPinning;
        private bool _enableRecoilAssist;

        public PokeInteraction(
            GetClosestSurfacePoint getClosestSurfacePoint,
            Func<float> timeProvider)
        {
            _getClosestSurfacePoint = getClosestSurfacePoint;
            _limiting = new Limiting(getClosestSurfacePoint);
            _softPinning = new SoftPinning(getClosestSurfacePoint);
            _recoil = new RecoilAssist(timeProvider);
            _resync = new Resync(timeProvider, getClosestSurfacePoint);

            ApplySettings(new Settings()); // Initialize to default settings
        }

        public void BeginTouch(Vector3 position)
        {
            _getClosestSurfacePoint(position,
                out _initialTouchPoint, out _initialTouchNormal);
            _limiting.Reset(_initialTouchPoint, _initialTouchNormal);
            _softPinning.Reset(_initialTouchPoint);
            _recoil.Reset(_initialTouchPoint, _initialTouchNormal);
            _resync.Reset(_initialTouchPoint, _initialTouchNormal);

            Position = _initialTouchPoint;
            Normal = _initialTouchNormal;
        }

        public void Tick(Vector3 position)
        {
            _limiting.Tick(position);

            if (_enablePositionPinning)
            {
                _softPinning.Tick(_limiting.Position);
                _resync.Tick(_softPinning.Position, _limiting.Position, IsRecoiled);
                Position = _resync.Position;
                Normal = _resync.Normal;
            }
            else
            {
                Position = _limiting.Position;
                Normal = _limiting.Normal;
            }

            if (_enableRecoilAssist)
            {
                bool wasRecoiled = IsRecoiled;
                _recoil.Tick(position, Position, Normal);
                IsRecoiled = _recoil.IsRecoiled;

                if (_enablePositionPinning && wasRecoiled && !IsRecoiled)
                {
                    // Reset pinning when re-selecting after recoil
                    float startDistance = Vector3.Distance(Position, _limiting.Position);
                    _softPinning.Reset(Position, startDistance);
                    _resync.Reset(Position, Normal);
                }
            }
            else
            {
                IsRecoiled = false;
            }
        }

        public void ApplySettings(Settings settings)
        {
            _enableRecoilAssist = settings.EnableRecoilAssist;
            _enablePositionPinning = settings.EnablePositionPinning;

            _limiting.NumSteps = settings.NumLimitingSteps;

            _softPinning.PinCurve = settings.PinCurve;
            _softPinning.PinDistance = settings.PinDistance;

            _recoil.EnterRecoilDistance = settings.EnterRecoilDistance;
            _recoil.ExitRecoilDistance = settings.ExitRecoilDistance;
            _recoil.MaxRecoilAmount = settings.MaxRecoilAmount;

            _recoil.EnableVelocityExpansion = settings.EnableVelocityExpansion;
            _recoil.VelExpansionDistance = settings.VelExpansionDistance;
            _recoil.VelExpansionDecayRate = settings.VelExpansionDecayRate;
            _recoil.VelExpansionMinSpeed = settings.VelExpansionMinSpeed;
            _recoil.VelExpansionMaxSpeed = settings.VelExpansionMaxSpeed;

            _recoil.EnableVelocityRetraction = settings.EnableVelocityRetraction;
            _recoil.VelRetractionDistance = settings.VelRetractionDistance;
            _recoil.VelRetractionDecayRate = settings.VelRetractionDecayRate;
            _recoil.VelRetractionMinSpeed = settings.VelRetractionMinSpeed;
            _recoil.VelRetractionMaxSpeed = settings.VelRetractionMaxSpeed;

            _recoil.EnableDynamicDecay = settings.EnableDynamicDecay;
            _recoil.DynamicDecayCurve = settings.DynamicDecayCurve;

            _resync.ResyncCurve = settings.ResyncCurve;
            _resync.ResyncDuration = settings.ResyncDuration;
        }

        ///////////////////////////////////////
        /// Processors
        ///////////////////////////////////////

        internal class Limiting
        {
            public Vector3 Position => _position;
            public Vector3 Normal => _normal;

            #region Settings

            public int NumSteps { get; set; }

            #endregion Settings

            private Vector3 _position;
            private Vector3 _normal;

            private readonly GetClosestSurfacePoint _getMinimalContact;

            public Limiting(GetClosestSurfacePoint getMinimalContact)
            {
                _getMinimalContact = getMinimalContact;
            }

            public void Reset(Vector3 initialTouchPoint, Vector3 initialTouchNormal)
            {
                _position = initialTouchPoint;
                _normal = initialTouchNormal;
            }

            public void Tick(Vector3 position)
            {
                // Step along (tangent to) the surface toward the target point
                // without penetrating the surface. Each step recomputes the
                // closest surface point and tangent vector.

                for (int i = 0; i < NumSteps; i++)
                {
                    Vector3 projected = position - Vector3.Project(
                        position - _position, _normal);
                    _position = Vector3.Lerp(_position,
                        projected, 1f / (NumSteps - i));
                    _getMinimalContact(_position,
                        out _position, out _normal);
                }
            }
        }

        internal class SoftPinning
        {
            public Vector3 Position => _position;
            public Vector3 Normal => _normal;

            #region Settings

            public float PinDistance { get; set; }
            public AnimationCurve PinCurve { get; set; }

            #endregion Settings

            private Vector3 _position;
            private Vector3 _normal;
            private Vector3 _initialTouchpoint;
            private float _normalizedPinValue;
            private float _startDistance;

            private readonly GetClosestSurfacePoint _getMinimalContact;

            public SoftPinning(GetClosestSurfacePoint getMinimalContact)
            {
                _getMinimalContact = getMinimalContact;
            }

            /// <summary>
            /// Reset the SoftPinning processor
            /// </summary>
            /// <param name="initialTouchPoint">The pinning start point, generally
            /// where the pointer started touching the surface.</param>
            /// <param name="startDistance">If the <paramref name="initialTouchPoint"/>
            /// differs from the position subsequently provided to the <see cref="Tick"/> method,
            /// provide the distance between these points here.</param>
            public void Reset(Vector3 initialTouchPoint, float startDistance = 0f)
            {
                _initialTouchpoint = initialTouchPoint;
                _normalizedPinValue = 0;
                _startDistance = Mathf.Max(startDistance, 0f);
            }

            public void Tick(Vector3 limited)
            {
                Vector3 initialToLimited = limited - _initialTouchpoint;
                float curDistance = initialToLimited.magnitude;
                _startDistance = Mathf.Min(_startDistance, curDistance);
                _normalizedPinValue = Mathf.Max(Mathf.Clamp01(
                    (curDistance - _startDistance) / PinDistance), _normalizedPinValue);
                _position = Vector3.Lerp(_initialTouchpoint,
                    limited, PinCurve.Evaluate(_normalizedPinValue));
                _getMinimalContact(_position, out _position, out _normal);
            }
        }

        internal class RecoilAssist
        {
            public bool IsRecoiled => _isRecoiled;
            public float TransitionThreshold => _transitionThreshold;
            public Vector3 Position => _position;
            public Vector3 Normal => _normal;

            #region Settings

            public float MaxRecoilAmount { get; set; }
            public float EnterRecoilDistance { get; set; }
            public float ExitRecoilDistance { get; set; }

            public bool EnableVelocityExpansion { get; set; }
            public float VelExpansionMinSpeed { get; set; }
            public float VelExpansionMaxSpeed { get; set; }
            public float VelExpansionDistance { get; set; }
            public float VelExpansionDecayRate { get; set; }

            public bool EnableVelocityRetraction { get; set; }
            public float VelRetractionMinSpeed { get; set; }
            public float VelRetractionMaxSpeed { get; set; }
            public float VelRetractionDistance { get; set; }
            public float VelRetractionDecayRate { get; set; }

            public bool EnableDynamicDecay { get; set; }
            public AnimationCurve DynamicDecayCurve { get; set; }

            #endregion Settings

            private bool _isRecoiled;
            private Vector3 _position;
            private Vector3 _normal;

            private Vector3 _prevActual;
            private float _velExpansionAmount;
            private float _dynamicDecayRate;
            private float _minMaxDepth;
            private float _lastUpdateTime;
            private float _transitionThreshold;

            private readonly Func<float> _timeProvider;

            public RecoilAssist(Func<float> timeProvider)
            {
                _timeProvider = timeProvider;
            }

            public void Reset(Vector3 initialTouchPoint, Vector3 initialTouchNormal)
            {
                _isRecoiled = false;
                _position = initialTouchPoint;
                _normal = initialTouchNormal;

                _prevActual = initialTouchPoint;
                _velExpansionAmount = 0f;
                _dynamicDecayRate = 0f;
                _minMaxDepth = 0f;
                _lastUpdateTime = _timeProvider();
            }

            public void Tick(Vector3 actual, Vector3 surfacePosition, Vector3 surfaceNormal)
            {
                bool wasRecoiled = _isRecoiled;

                Vector3 surfaceToActual = actual - surfacePosition;
                float depth = Math.Max(0f, Vector3.Dot(surfaceToActual, -surfaceNormal));

                // Handle velocity expansion & decay
                UpdateVelocityExpansion(actual, surfaceNormal);

                if (!_isRecoiled)
                {
                    float expansionAmount = EnableVelocityExpansion ? _velExpansionAmount : 0;
                    float targetThresholdOffset = EnterRecoilDistance + expansionAmount;

                    if (depth <= _minMaxDepth) // Retracted past the velocity expansion threshold
                    {
                        if (EnableDynamicDecay)
                        {
                            UpdateDynamicDecay(actual, surfaceNormal);
                            _minMaxDepth = Mathf.Lerp(_minMaxDepth, depth, _dynamicDecayRate);
                        }
                    }
                    else
                    {
                        // Max depth here really isn't a "max depth". It's a fixed offset from your current
                        // depth, the offset being (current depth - velocity expansion amount). If you either
                        // retract your finger farther in one frame than the expansion amount, OR the expansion
                        // amount decays to zero, then you can actually enter recoil. Kind of goofy.
                        _minMaxDepth = depth - expansionAmount;
                    }

                    _transitionThreshold = _minMaxDepth - EnterRecoilDistance;
                }
                else
                {
                    // HACK: Do this again. Why? Why not? It runs twice per frame in PokeInteractor:442
                    // I don't think it's supposed to, but the tuning values are likely tied to this
                    // behavior so in the spirit of matching things, we do it.
                    UpdateVelocityExpansion(actual, surfaceNormal);

                    float expansionAmount = EnableVelocityRetraction ? _velExpansionAmount : 0;
                    float targetThresholdOffset = ExitRecoilDistance + expansionAmount;

                    // Velocity Retraction works completely differently than velocity expansion, but
                    // really isn't supposed to. Here, the threshold doesn't actually decay as you increase
                    // depth, if your forward speed exceeds the decay rate. So basically this means you
                    // have to poke extra-deep to exit recoil.
                    _transitionThreshold = Mathf.Min(_transitionThreshold, depth + targetThresholdOffset);
                }

                // Update recoil state
                float belowThresholdAmount = Mathf.Max(0, _transitionThreshold - depth);
                float recoilAmount = Mathf.Min(belowThresholdAmount, MaxRecoilAmount);
                _isRecoiled = recoilAmount > 0;

                // Immediately after crossing recoil threshold, shift threshold to min distances
                if (_isRecoiled != wasRecoiled)
                {
                    _velExpansionAmount = 0f;
                    _dynamicDecayRate = 0f;
                    _minMaxDepth = 0;

                    //Now Entering Hack City

                    // On the frame of recoil state change, the old PokeInteractor does the
                    // velocity expansion calculation twice. This calculation is destructive,
                    // since it modified the velocity expansion value. If we don't do this here,
                    // the values don't quite match.
                    UpdateVelocityExpansion(actual, surfaceNormal);

                    // Since we are taking the min of the transition threshold in retraction,
                    // We need to make set it to maxValue so it is allowed to grow.
                    _transitionThreshold = _isRecoiled ? float.MaxValue : 0f;

                    // Leaving Hack City
                }

                // Update output values
                _position = surfacePosition + surfaceNormal * recoilAmount;
                _normal = surfaceNormal;

                // Update previous values
                _prevActual = actual;
                _lastUpdateTime = _timeProvider();
            }

            void UpdateVelocityExpansion(Vector3 actual, Vector3 surfaceNormal)
            {
                float minSpeed = _isRecoiled ? VelRetractionMinSpeed : VelExpansionMinSpeed;
                float maxSpeed = _isRecoiled ? VelRetractionMaxSpeed : VelExpansionMaxSpeed;
                float distance = _isRecoiled ? VelRetractionDistance : VelExpansionDistance;
                float decayAmt = _isRecoiled ? VelRetractionDecayRate : VelExpansionDecayRate;
                Vector3 normal = _isRecoiled ? surfaceNormal : -surfaceNormal;

                float deltaTime = _timeProvider() - _lastUpdateTime;
                Vector3 relativeDelta = actual - _prevActual;
                float normalVelocity = Mathf.Max(0, Vector3.Dot(relativeDelta, normal));
                normalVelocity = deltaTime > 0 ? normalVelocity / deltaTime : 0f;
                float adjustment = Mathf.InverseLerp(minSpeed, maxSpeed, normalVelocity);
                float targetVelExpansion = Mathf.Clamp01(adjustment) * distance;
                float decayRate = decayAmt * deltaTime;

                _velExpansionAmount = Math.Max(targetVelExpansion, _velExpansionAmount - decayRate);
            }

            void UpdateDynamicDecay(Vector3 actual, Vector3 surfaceNormal)
            {
                float deltaTime = _timeProvider() - _lastUpdateTime;
                Vector3 relativeDelta = actual - _prevActual;
                Vector3 normalDeltaWorld = Vector3.Project(relativeDelta, surfaceNormal);
                float normalRatio = relativeDelta.sqrMagnitude > 0.0000001f ?
                    normalDeltaWorld.magnitude / relativeDelta.magnitude : 1f;

                _dynamicDecayRate = DynamicDecayCurve.Evaluate(normalRatio) * deltaTime;
            }
        }

        internal class Resync
        {
            public Vector3 Position => _position;
            public Vector3 Normal => _normal;

            #region Settings
            public float ResyncDuration { get; set; }
            public AnimationCurve ResyncCurve { get; set; }

            #endregion Settings

            private Vector3 _position;
            private Vector3 _normal;

            private float _resyncTime;
            private float _lastUpdateTime;

            private readonly Func<float> _timeProvider;
            private readonly GetClosestSurfacePoint _getMinimalContact;

            public Resync(Func<float> timeProvider,
                GetClosestSurfacePoint getMinimalContact)
            {
                _timeProvider = timeProvider;
                _getMinimalContact = getMinimalContact;
            }

            public void Reset(Vector3 position, Vector3 normal)
            {
                _position = position;
                _normal = normal;
                _resyncTime = 0f;
                _lastUpdateTime = _timeProvider();
            }

            public void Tick(Vector3 fromPos, Vector3 toPos, bool sync)
            {
                if (sync)
                {
                    float deltaTime = _timeProvider() - _lastUpdateTime;
                    _resyncTime += deltaTime;
                }

                float resyncAmt = Mathf.Approximately(ResyncDuration, 0f) ?
                    1f : Mathf.Clamp01(_resyncTime / ResyncDuration);
                resyncAmt = Mathf.Clamp01(ResyncCurve.Evaluate(resyncAmt));

                _position = Vector3.Lerp(fromPos, toPos, resyncAmt);
                _getMinimalContact(_position, out _position, out _normal);
                _lastUpdateTime = _timeProvider();
            }
        }
    }
}
