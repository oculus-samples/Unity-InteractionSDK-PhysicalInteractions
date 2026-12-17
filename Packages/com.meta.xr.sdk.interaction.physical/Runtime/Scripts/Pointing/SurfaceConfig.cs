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
using Meta.XR.Interaction.Detectors;
using Oculus.Interaction;
using Oculus.Interaction.Surfaces;
using UnityEngine;

namespace Meta.XR.Interaction.Pointing
{
    /// <summary>
    /// Defines the surface that pointing interactions hit on an Interactable, separately from the
    /// colliders used for physics detection. The surface is either an <see cref="ISurface"/> or a
    /// list of colliders. Without this component, pointing interactions use the Interactable's
    /// detection colliders.
    /// </summary>
    [RequireComponent(typeof(Interactable))]
    public class SurfaceConfig : MonoBehaviour, IConecastTarget,
        RayInteractor.IInteractionSetup
    {
        public enum SurfaceType
        {
            Surface,
            Colliders,
        }

        /// <summary>Exposes the configured colliders as an <see cref="ISurface"/>.</summary>
        private sealed class CollidersSurface : ISurface
        {
            private readonly SurfaceConfig _owner;

            public CollidersSurface(SurfaceConfig owner) => _owner = owner;

            public Transform Transform => _owner.transform;

            public bool Raycast(in Ray ray, out SurfaceHit hit, float maxDistance = 0) =>
                ColliderQueries.Raycast(_owner.Colliders, ray, maxDistance, out hit);

            public bool ClosestSurfacePoint(in Vector3 point, out SurfaceHit hit, float maxDistance = 0) =>
                ColliderQueries.ClosestSurfacePoint(_owner.Colliders, point, maxDistance, out hit);
        }

        [SerializeField]
        [Tooltip("Whether the surface is an ISurface or a list of colliders.")]
        private SurfaceType _surfaceType = SurfaceType.Surface;

        [SerializeField, Interface(typeof(ISurface))]
        [Tooltip("The surface hit by pointing interactions.")]
        private UnityEngine.Object _surface;
        private ISurface Surface { get; set; }

        [SerializeField, Optional, Interface(typeof(ISurface))]
        [Tooltip("The surface raycast against while selected, so that dragging continues past " +
                 "the edge of the surface. If unset, the surface's backing surface is used if " +
                 "it is a patch, otherwise the surface itself.")]
        private UnityEngine.Object _backingSurface;
        private ISurface BackingSurface { get; set; }

        [SerializeField]
        [Tooltip("The colliders hit by pointing interactions. They do not need to be linked to " +
                 "the Interactable for physics detection.")]
        private Collider[] _colliders = Array.Empty<Collider>();

        [SerializeField, Optional]
        [Tooltip("A canvas whose elements are conecast as children of this surface.")]
        private ConecastableCanvas _canvas;

        private CollidersSurface _collidersSurface;
        private ulong _id = UniqueId.NULL_ID;
        protected bool _started = false;

        public ulong Id => _id == UniqueId.NULL_ID ? _id = UniqueId.Next() : _id;

        public SurfaceType Type => _surfaceType;

        private IReadOnlyList<Collider> Colliders => _colliders ?? Array.Empty<Collider>();

        /// <summary>
        /// The surface hit by pointing interactions: the <see cref="ISurface"/>, or the colliders.
        /// </summary>
        private ISurface ActiveSurface => _surfaceType == SurfaceType.Surface
            ? Surface
            : _collidersSurface ??= new CollidersSurface(this);

        /// <summary>The surface raycast against while selected.</summary>
        private ISurface SelectionSurface
        {
            get
            {
                if (BackingSurface != null)
                {
                    return BackingSurface;
                }

                ISurface surface = ActiveSurface;
                return surface is ISurfacePatch patch ? patch.BackingSurface : surface;
            }
        }

        protected virtual void Awake()
        {
            Surface ??= _surface as ISurface;
            BackingSurface ??= _backingSurface as ISurface;
        }

        protected virtual void Start()
        {
            this.BeginStart(ref _started);
            if (_surfaceType == SurfaceType.Surface)
            {
                this.AssertField(Surface, nameof(_surface));
            }
            else
            {
                this.AssertCollectionField(_colliders, nameof(_colliders));
            }
            this.EndStart(ref _started);
        }

        #region IInteractionSetup

        ISurface RayInteractor.IInteractionSetup.Surface => ActiveSurface;
        ISurface RayInteractor.IInteractionSetup.SelectionSurface => SelectionSurface;

        #endregion IInteractionSetup

        #region IConecastTarget

        ulong IConecastTarget.Id => Id;

        bool IConecastTarget.TryConecast(in Cone cone, out Vector3 hitPoint, out Vector3 surfaceNormal)
        {
            if (_surfaceType == SurfaceType.Colliders)
            {
                return ColliderQueries.TryConecast(Colliders, cone, out hitPoint, out surfaceNormal);
            }

            if (Surface == null)
            {
                hitPoint = default;
                surfaceNormal = default;
                return false;
            }

            if (cone.RadiusAngle < float.Epsilon)
            {
                if (Surface.Raycast(cone.Ray, out var hit, cone.Length))
                {
                    hitPoint = hit.Point;
                    surfaceNormal = hit.Normal;
                    return true;
                }

                hitPoint = default;
                surfaceNormal = default;
                return false;
            }

            return Surface.TryConecast(cone, out hitPoint, out surfaceNormal);
        }

        bool IConecastTarget.TryGetChildren(IList<IConecastTarget> children)
        {
            return _canvas != null && ConecastableCanvas.TryGetTargetsForRootCanvas(_canvas, children);
        }

        #endregion IConecastTarget

        #region Inject

        public void InjectAllSurfaceConfig(ISurface surface)
        {
            InjectSurfaceType(SurfaceType.Surface);
            InjectSurface(surface);
        }

        public void InjectAllSurfaceConfig(Collider[] colliders)
        {
            InjectSurfaceType(SurfaceType.Colliders);
            InjectColliders(colliders);
        }

        public void InjectSurfaceType(SurfaceType surfaceType)
        {
            _surfaceType = surfaceType;
        }

        public void InjectSurface(ISurface surface)
        {
            _surface = surface as UnityEngine.Object;
            Surface = surface;
        }

        public void InjectOptionalBackingSurface(ISurface backingSurface)
        {
            _backingSurface = backingSurface as UnityEngine.Object;
            BackingSurface = backingSurface;
        }

        public void InjectColliders(Collider[] colliders)
        {
            _colliders = colliders;
        }

        public void InjectOptionalCanvas(ConecastableCanvas canvas)
        {
            _canvas = canvas;
        }

        #endregion Inject
    }
}
