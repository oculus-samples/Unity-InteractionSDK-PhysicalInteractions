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
    /// Spatial queries against a set of colliders treated as one surface. Null, disabled and
    /// inactive colliders are skipped.
    /// </summary>
    internal static class ColliderQueries
    {
        // Extends normal-probing raycasts past the target point to tolerate surface-query rounding.
        private const float NormalProbePadding = 0.001f;

        public static bool IsQueryable(Collider collider) =>
            collider != null && collider.enabled && collider.gameObject.activeInHierarchy;

        /// <summary>
        /// The nearest raycast hit across <paramref name="colliders"/>. A
        /// <paramref name="maxDistance"/> of zero or less is unconstrained.
        /// </summary>
        public static bool Raycast(IReadOnlyList<Collider> colliders, in Ray ray, float maxDistance,
            out SurfaceHit hit)
        {
            hit = default;
            float closestDistance = maxDistance > 0f ? maxDistance : float.PositiveInfinity;
            bool found = false;
            for (int i = 0; i < colliders.Count; i++)
            {
                Collider collider = colliders[i];
                if (IsQueryable(collider) &&
                    collider.Raycast(ray, out RaycastHit raycastHit, closestDistance))
                {
                    closestDistance = raycastHit.distance;
                    hit = new SurfaceHit
                    {
                        Point = raycastHit.point,
                        Normal = raycastHit.normal,
                        Distance = raycastHit.distance,
                    };
                    found = true;
                }
            }
            return found;
        }

        /// <summary>
        /// The nearest surface point to <paramref name="point"/> across <paramref name="colliders"/>.
        /// A <paramref name="maxDistance"/> of zero or less is unconstrained. Non-convex
        /// <see cref="MeshCollider"/>s are skipped, as <see cref="Collider.ClosestPoint"/> does not
        /// support them, and a point inside a collider is its own closest point.
        /// </summary>
        public static bool ClosestSurfacePoint(IReadOnlyList<Collider> colliders, in Vector3 point,
            float maxDistance, out SurfaceHit hit)
        {
            hit = default;
            float closestDistance = maxDistance > 0f ? maxDistance : float.PositiveInfinity;
            bool found = false;
            for (int i = 0; i < colliders.Count; i++)
            {
                Collider collider = colliders[i];
                if (!IsQueryable(collider) || !SupportsClosestPoint(collider))
                {
                    continue;
                }

                Vector3 closestPoint = collider.ClosestPoint(point);
                float distance = Vector3.Distance(point, closestPoint);
                if (distance > closestDistance)
                {
                    continue;
                }

                closestDistance = distance;
                hit = new SurfaceHit
                {
                    Point = closestPoint,
                    Normal = GetNormal(collider, point, closestPoint),
                    Distance = distance,
                };
                found = true;
            }
            return found;
        }

        /// <summary>
        /// Finds the point across <paramref name="colliders"/> that best fits the cone: a hit along
        /// the cone axis if there is one, otherwise each collider's surface point nearest the axis,
        /// keeping the in-cone point with the smallest angle to the axis, then the nearest.
        /// A cone with no radius is a raycast.
        /// </summary>
        public static bool TryConecast(IReadOnlyList<Collider> colliders, in Cone cone,
            out Vector3 hitPoint, out Vector3 hitNormal)
        {
            if (Raycast(colliders, cone.Ray, cone.Length, out SurfaceHit axisHit))
            {
                hitPoint = axisHit.Point;
                hitNormal = axisHit.Normal;
                return true;
            }

            hitPoint = default;
            hitNormal = default;
            if (Mathf.Approximately(cone.RadiusAngle, 0f))
            {
                return false;
            }

            float bestAngle = float.PositiveInfinity;
            float bestSqDistance = float.PositiveInfinity;
            bool found = false;
            for (int i = 0; i < colliders.Count; i++)
            {
                Collider collider = colliders[i];
                if (!IsQueryable(collider) ||
                    !TryGetPointNearAxis(collider, cone, out Vector3 point, out Vector3 normal) ||
                    !cone.Contains(point))
                {
                    continue;
                }

                Vector3 originToPoint = point - cone.Origin;
                float angle = Vector3.Angle(cone.Direction, originToPoint);
                float sqDistance = originToPoint.sqrMagnitude;
                if (angle < bestAngle || (angle == bestAngle && sqDistance < bestSqDistance))
                {
                    bestAngle = angle;
                    bestSqDistance = sqDistance;
                    hitPoint = point;
                    hitNormal = normal;
                    found = true;
                }
            }
            return found;
        }

        /// <summary>
        /// Finds a point on <paramref name="collider"/>'s surface near the cone axis: the surface
        /// point closest to where the collider is nearest the axis. Non-convex
        /// <see cref="MeshCollider"/>s instead raycast from the cone origin toward their bounds.
        /// </summary>
        private static bool TryGetPointNearAxis(Collider collider, in Cone cone,
            out Vector3 point, out Vector3 normal)
        {
            if (!SupportsClosestPoint(collider))
            {
                Vector3 boundsPoint = collider.ClosestPointOnBounds(
                    ProjectOntoAxis(cone, collider.bounds.center));
                Vector3 toBounds = boundsPoint - cone.Origin;
                if (toBounds.sqrMagnitude > Mathf.Epsilon &&
                    collider.Raycast(new Ray(cone.Origin, toBounds), out RaycastHit hit, cone.Length))
                {
                    point = hit.point;
                    normal = hit.normal;
                    return true;
                }

                point = default;
                normal = default;
                return false;
            }

            Vector3 nearestToOrigin = collider.ClosestPoint(cone.Origin);
            Vector3 axisPoint = ProjectOntoAxis(cone, nearestToOrigin);
            point = collider.ClosestPoint(axisPoint);
            normal = GetNormal(collider, axisPoint, point);
            if (normal == Vector3.zero)
            {
                normal = -cone.Direction;
            }
            return true;
        }

        private static Vector3 ProjectOntoAxis(in Cone cone, Vector3 worldPoint)
        {
            float t = Mathf.Clamp(Vector3.Dot(worldPoint - cone.Origin, cone.Direction), 0f, cone.Length);
            return cone.Origin + cone.Direction * t;
        }

        /// <summary>
        /// The surface normal at <paramref name="surfacePoint"/>, found by raycasting to it from
        /// <paramref name="from"/>. Falls back to the direction from the collider's bounds
        /// center, or zero if <paramref name="from"/> is on or inside the surface and the point is
        /// at the center.
        /// </summary>
        private static Vector3 GetNormal(Collider collider, Vector3 from, Vector3 surfacePoint)
        {
            Vector3 offset = surfacePoint - from;
            float distance = offset.magnitude;
            if (distance > Mathf.Epsilon &&
                collider.Raycast(new Ray(from, offset / distance), out RaycastHit hit,
                    distance + NormalProbePadding))
            {
                return hit.normal;
            }

            Vector3 outward = surfacePoint - collider.bounds.center;
            return outward.sqrMagnitude > Mathf.Epsilon ? outward.normalized : Vector3.zero;
        }

        private static bool SupportsClosestPoint(Collider collider) =>
            collider is not MeshCollider { convex: false };
    }
}
