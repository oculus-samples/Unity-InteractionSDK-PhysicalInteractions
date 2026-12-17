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

using System.Collections.Generic;
using Oculus.Interaction;
using Oculus.Interaction.Surfaces;
using UnityEngine;

namespace Meta.XR.Interaction.Detectors
{
    /// <summary>
    /// A list of colliders exposed as an <see cref="ISurface"/> and an
    /// <see cref="IConecastTarget"/>. Used as the default surface and conecast target for
    /// interactables that do not provide their own.
    /// </summary>
    internal sealed class ColliderListTarget : ISurface, IConecastTarget
    {
        public List<Collider> Colliders { get; } = new();

        /// <summary>The conecast target id, assigned by the owner.</summary>
        public ulong Id { get; set; }

        public Transform Transform { get; set; }

        /// <summary>
        /// Replaces the colliders with every collider that resolves to
        /// <paramref name="interactable"/>.
        /// </summary>
        public void SetFromInteractable(Interactable interactable)
        {
            Clear();
            Transform = interactable.transform;
            Id = interactable.Id;
            InteractableDetectionUtils.ResolveInteractableToColliders(interactable, Colliders);
        }

        public void Clear()
        {
            Colliders.Clear();
            Transform = null;
            Id = UniqueId.NULL_ID;
        }

        public bool Raycast(in Ray ray, out SurfaceHit hit, float maxDistance = 0) =>
            ColliderQueries.Raycast(Colliders, ray, maxDistance, out hit);

        public bool ClosestSurfacePoint(in Vector3 point, out SurfaceHit hit, float maxDistance = 0) =>
            ColliderQueries.ClosestSurfacePoint(Colliders, point, maxDistance, out hit);

        bool IConecastTarget.TryConecast(in Cone cone, out Vector3 hitPoint, out Vector3 surfaceNormal) =>
            ColliderQueries.TryConecast(Colliders, cone, out hitPoint, out surfaceNormal);

        bool IConecastTarget.TryGetChildren(IList<IConecastTarget> children) => false;
    }
}
