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
using System;
using Meta.XR.Interaction.Events;
using Oculus.Interaction;
using Oculus.Interaction.Surfaces;
using UnityEngine.Pool;

namespace Meta.XR.Interaction.Pointing
{
    public class PokeInteractor : Interactor,
        ITimeConsumer
    {
        public interface IInteractionSetup
        {
            PokeInteraction.Settings SurfaceSettings { get; }
            ISurfacePatch SurfacePatch { get; }
            float EnterHoverNormal { get; }
            float EnterHoverTangent { get; }
            float ExitHoverNormal { get; }
            float ExitHoverTangent { get; }
            float CancelSelectNormal { get; }
            float CancelSelectTangent { get; }
            float CloseDistanceThreshold { get; }
        }

        [SerializeField, Interface(typeof(IInteractableProvider))]
        private UnityEngine.Object _interactableProvider;
        private IInteractableProvider InteractableProvider => _interactableProvider as IInteractableProvider;

        [SerializeField]
        [Optional]
        [Tooltip("The poke origin tracks the provided transform. " +
            "If not assigned, defaults to the transform of this GameObject.")]
        private Transform _pointTransform;

        protected Transform PointTransform => _pointTransform == null ? transform : _pointTransform;

        [SerializeField]
        [Tooltip("(Meters, World) The radius of the sphere positioned at the origin.")]
        private float _radius = 0.005f;

        [SerializeField]
        [Tooltip("(Meters, World) A poke unselect fires when the poke origin surpasses this " +
         "distance above a surface.")]
        private float _touchReleaseThreshold = 0.002f;

        private PokeInteraction _pokeInteraction;
        private readonly PokeInteractionDebugVisuals _debugVisuals = new();
        private Func<float> _timeProvider;
        private Interactable _selectingInteractable;
        private bool _isHovering = false;
        private bool _isTouching = false;

        // Change passed surface event to fire from state changes of PokeInteraction?
        public Action<bool> WhenPassedSurfaceChanged = delegate { };
        private bool _isPassedSurface;
        public bool IsPassedSurface
        {
            get
            {
                return _isPassedSurface;
            }
            set
            {
                bool previousValue = _isPassedSurface;
                _isPassedSurface = value;
                if (value != previousValue)
                {
                    WhenPassedSurfaceChanged.Invoke(value);
                }
            }
        }

        public Vector3 Origin { get; private set; }
        public float Radius => _radius;
        public Vector3 TouchPoint { get; private set; }
        public Vector3 TouchNormal { get; private set; }

        private Vector3 _localOrigin;

        private Predicate<Interactable> _candidateFilter;
        private (Interactable interactable, IInteractionSetup setup) _cachedSetup;
        private bool TryGetSetup(Interactable interactable, out IInteractionSetup setup)
        {
            if (interactable == null)
            {
                _cachedSetup = (null, null);
            }
            else if (_cachedSetup.interactable != interactable)
            {
                interactable.TryGetComponent<IInteractionSetup>(out var found);
                _cachedSetup = (interactable, found);
            }

            setup = _cachedSetup.setup;
            return setup != null;
        }

        private void GetClosestSurfacePoint(Vector3 point,
            out Vector3 position, out Vector3 normal)
        {
            TryGetSetup(Interactable, out var setup);
            ISurface surface = setup.SurfacePatch.BackingSurface;
            if (surface != null && surface.ClosestSurfacePoint(
                    surface.Transform.TransformPointUnscaled(point), out SurfaceHit hit))
            {
                position = surface.Transform.InverseTransformPointUnscaled(hit.Point);
                normal = surface.Transform.InverseTransformDirection(hit.Normal).normalized;
                position += normal * Radius;
            }
            else
            {
                position = default;
                normal = default;
            }
        }
        private float GetTime() => _timeProvider();

        protected override void Awake()
        {
            base.Awake();
            _timeProvider = () => Time.time;
            _pokeInteraction = new PokeInteraction(
                GetClosestSurfacePoint, GetTime);
            _candidateFilter = this.DefaultInteractionFilter();
        }

        public void SetTimeProvider(Func<float> timeProvider)
        {
            _timeProvider = timeProvider;
        }

        protected override void DoPreprocess()
        {
            bool wasTouching = _isTouching;

            Origin = _localOrigin = PointTransform.position;

            if (TryGetSetup(Interactable, out var setup))
            {
                // World to Local
                _localOrigin = setup.SurfacePatch.BackingSurface.Transform
                    .InverseTransformPointUnscaled(Origin);

                float hoverThreshold = _isHovering ?
                    setup.ExitHoverNormal :
                    setup.EnterHoverNormal;

                float touchThreshold = _isTouching ?
                    _touchReleaseThreshold :
                    0;

                _isHovering = SurfaceUtils.ComputeDistanceAbove(
                    setup.SurfacePatch, Origin, Radius) <
                    hoverThreshold;
                _isTouching = SurfaceUtils.ComputeDistanceAbove(
                    setup.SurfacePatch, Origin, Radius) <
                    touchThreshold;
            }
            else
            {
                _isHovering = false;
                _isTouching = false;
            }

            if (_isTouching != wasTouching)
            {
                if (_isTouching)
                {
                    _pokeInteraction.BeginTouch(_localOrigin);
                }
            }

            _selectingInteractable = _isTouching ? Interactable : null;
            IsPassedSurface = _isTouching;
        }

        protected override Interactable ComputeCandidate()
        {
            if (_selectingInteractable != null)
            {
                return _selectingInteractable;
            }

            Interactable result = null;
            IInteractionSetup resultSetup = null;

            var interactables = ListPool<Interactable>.Get();
            InteractableProvider.GetInteractables(interactables, _candidateFilter);

            float closestNormalDistance = float.MaxValue;
            float closestTangentDistance = float.MaxValue;

            foreach (var interactable in interactables)
            {
                if (!TryGetSetup(interactable, out var setup))
                {
                    continue;
                }

                if (!setup.SurfacePatch.ClosestSurfacePoint(
                    Origin, out SurfaceHit patchHit))
                {
                    continue;
                }

                Vector3 closestSurfacePoint = patchHit.Point;
                Vector3 closestSurfaceNormal = patchHit.Normal;
                Vector3 surfaceToPoint = Origin - closestSurfacePoint;

                if (surfaceToPoint.magnitude != 0f)
                {
                    // Check if our position is above the surface
                    if (Vector3.Dot(surfaceToPoint, closestSurfaceNormal) > 0f)
                    {
                        float tangentDistance = SurfaceUtils.ComputeTangentDistance(
                            setup.SurfacePatch, Origin, Radius);

                        float tangentThreshold = interactable == Interactable ?
                            setup.ExitHoverTangent :
                            setup.EnterHoverTangent;
                        if (tangentDistance > tangentThreshold)
                        {
                            continue;
                        }

                        float normalDistance = SurfaceUtils.ComputeDistanceAbove(
                            setup.SurfacePatch, Origin, Radius);

                        float normalThreshold = interactable == Interactable ?
                            setup.ExitHoverNormal :
                            setup.EnterHoverNormal;
                        if (normalDistance >= normalThreshold)
                        {
                            continue;
                        }

                        float closeThreshold = setup.CloseDistanceThreshold;

                        if (normalDistance > closestNormalDistance + closeThreshold)
                        {
                            continue;
                        }

                        if (result == null || normalDistance < closestNormalDistance -
                            resultSetup.CloseDistanceThreshold)
                        {
                            closestNormalDistance = normalDistance;
                            closestTangentDistance = tangentDistance;
                            result = interactable;
                            resultSetup = setup;
                            continue;
                        }

                        if (tangentDistance < closestTangentDistance)
                        {
                            closestNormalDistance = normalDistance;
                            closestTangentDistance = tangentDistance;
                            result = interactable;
                            resultSetup = setup;
                        }
                    }
                }
            }

            ListPool<Interactable>.Release(interactables);

            return result;
        }

        private void UpdatePokeInteraction(Interactable interactable)
        {
            TryGetSetup(interactable, out var setup);
            _pokeInteraction.ApplySettings(setup.SurfaceSettings);
            _pokeInteraction.Tick(_localOrigin);

            TouchPoint = setup.SurfacePatch.BackingSurface.Transform.TransformPointUnscaled(_pokeInteraction.Position);
            TouchNormal = setup.SurfacePatch.BackingSurface.Transform.TransformDirection(_pokeInteraction.Normal);
            TouchPoint -= TouchNormal * Radius;
        }

        /// <summary>
        /// Adds the poke origin, recoil transition point and poke depth point while touching a surface.
        /// </summary>
        protected override void DrawDebug()
        {
            base.DrawDebug();

            if (!_isTouching || !TryGetSetup(Interactable, out var setup))
            {
                return;
            }

            DebugGizmos.LineWidth = 0.005f;
            DebugGizmos.Color = Color.white;
            DebugGizmos.DrawPoint(Origin);
            _debugVisuals.Draw(_pokeInteraction, _localOrigin, Radius,
                setup.SurfacePatch.BackingSurface.Transform);
        }

        protected override Pose ComputePointerOriginPose()
        {
            return PointTransform.GetPose();
        }

        protected override Pose ComputePointerPose()
        {
            return new Pose(TouchPoint, Quaternion.LookRotation(TouchNormal));
        }

        protected override void DoHoverUpdate()
        {
            if (_isTouching)
            {
                UpdatePokeInteraction(Interactable);
            }
            else if (TryGetSetup(Interactable, out var setup) &&
                setup.SurfacePatch.ClosestSurfacePoint(Origin, out var backingHit))
            {
                TouchPoint = backingHit.Point;
                TouchNormal = backingHit.Normal;
            }
        }

        protected override void DoSelectUpdate()
        {
            if (_isTouching)
            {
                if (Interactable != null && ShouldCancel(Interactable))
                {
                    InteractionEvent.Rent(Id)
                        .AddCancellationRequest(CancelReason.Rejected)
                        .Dispatch(_connector);
                    _isTouching = false;
                    _selectingInteractable = null;
                    IsPassedSurface = false;
                    return;
                }

                UpdatePokeInteraction(Interactable);
            }
        }

        private bool ShouldCancel(Interactable interactable)
        {
            if (!TryGetSetup(interactable, out var setup))
            {
                return false;
            }

            if (setup.CancelSelectNormal > 0f &&
                SurfaceUtils.ComputeDepth(setup.SurfacePatch, Origin, Radius) >
                setup.CancelSelectNormal)
            {
                return true;
            }

            if (setup.CancelSelectTangent > 0f &&
                SurfaceUtils.ComputeTangentDistance(setup.SurfacePatch, Origin, Radius) >
                setup.CancelSelectTangent)
            {
                return true;
            }

            return false;
        }

        protected override bool ComputeShouldSelect()
        {
            return _isTouching && !_pokeInteraction.IsRecoiled;
        }

        protected override bool ComputeShouldUnselect()
        {
            return !_isTouching || _pokeInteraction.IsRecoiled;
        }
    }
}
