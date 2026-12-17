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

using Oculus.Interaction;
using Oculus.Interaction.Grab;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Pool;

namespace Meta.XR.Interaction.Detectors
{
    /// <summary>
    /// Tracks interactables and their colliders inside a trigger volume, exposing
    /// one scored hit per interactable. Geometry and scoring origin are sampled
    /// lazily once between physics ticks, unless trigger membership changes.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class ColliderDetector : MonoBehaviour, IInteractableProvider,
        ICandidateProvider
    {
        /// <summary>Scored geometry cached between detector updates.</summary>
        internal readonly struct Result
        {
            public readonly Interactable Interactable;
            public readonly Pose OriginPoseWorld;
            public readonly Vector3 HitPointWorld;
            public readonly Vector3 HitNormalWorld;
            public readonly GrabPoseScore Score;

            public Result(Interactable interactable, Pose originPoseWorld,
                Vector3 hitPointWorld, Vector3 hitNormalWorld, GrabPoseScore score)
            {
                Interactable = interactable;
                OriginPoseWorld = originPoseWorld;
                HitPointWorld = hitPointWorld;
                HitNormalWorld = hitNormalWorld;
                Score = score;
            }
        }

        [SerializeField, Optional]
        [Tooltip("Origin used to score near hits. Defaults to this detector's transform.")]
        private Transform _scoringOrigin;

        public Transform ScoringOrigin => _scoringOrigin != null ? _scoringOrigin : transform;

        private readonly ColliderInteractableCache _cache = new();
        private readonly List<Result> _results = new();
        private bool _needsResultsUpdate = true;
        private static readonly Comparison<Result> _resultComparer =
            (first, second) => first.Score.CompareTo(second.Score);

        public void GetInteractables(IList<Interactable> interactables, Predicate<Interactable> filter = null)
        {
            UpdateResults();
            foreach (var result in _results)
            {
                if (filter == null || filter(result.Interactable))
                {
                    interactables.Add(result.Interactable);
                }
            }
        }

        void ICandidateProvider.GetCandidates(Func<CandidateData> factory,
            Predicate<Interactable> filter, IList<CandidateData> candidates)
        {
            UpdateResults();
            foreach (var result in _results)
            {
                if (filter != null && !filter(result.Interactable))
                {
                    continue;
                }

                var candidate = factory();
                candidate.Interactable = result.Interactable;
                candidate.OriginPoseWorld = result.OriginPoseWorld;
                candidate.HitPointWorld = result.HitPointWorld;
                candidate.HitNormalWorld = result.HitNormalWorld;
                candidates.Add(candidate);
            }
        }

        private void UpdateResults()
        {
            if (!_needsResultsUpdate)
            {
                return;
            }

            _results.Clear();
            Pose originPose = ScoringOrigin.GetPose();
            _cache.GetTrackedResults(originPose, _results);
            _results.Sort(_resultComparer);
            _needsResultsUpdate = false;
        }

        protected virtual void FixedUpdate()
        {
            _needsResultsUpdate = true;
        }

        #region Inject

        /// <summary>Sets the optional scoring transform; null restores the detector origin.</summary>
        public void InjectScoringOrigin(Transform scoringOrigin)
        {
            _scoringOrigin = scoringOrigin;
        }

        #endregion

        private void OnTriggerEnter(Collider other)
        {
            _cache.AddOrUpdate(other);
            _needsResultsUpdate = true;
        }

        private void OnTriggerExit(Collider other)
        {
            _cache.Remove(other);
            _needsResultsUpdate = true;
        }

        private void OnDisable()
        {
            _cache.Clear();
            _results.Clear();
            _needsResultsUpdate = true;
        }

        /// <summary>
        /// Locates an Interactable from a Collider using <see cref="InteractableRef"/>, and
        /// caches the association. Prunes null entries from the cache lazily, and prunes
        /// disabled colliders.
        /// </summary>
        internal class ColliderInteractableCache
        {
            /// <summary>
            /// Implementation of <see cref="CollectionPool{TCollection, TItem}"> that works with Queues
            /// </summary>
            /// <typeparam name="TItem"></typeparam>
            private class QueuePool<TItem>
            {
                internal static readonly ObjectPool<Queue<TItem>> _pool =
                    new ObjectPool<Queue<TItem>>(() => new Queue<TItem>(), null, (q) => q.Clear());

                public static PooledObject<Queue<TItem>> Get(out Queue<TItem> value) => _pool.Get(out value);
                public static Queue<TItem> Get() => _pool.Get();
                public static void Release(Queue<TItem> toRelease) => _pool.Release(toRelease);
            }

            private readonly Dictionary<Collider, HashSet<Interactable>> _colliderToInteractables = new();
            private readonly Dictionary<Interactable, HashSet<Collider>> _interactableToColliders = new();
            private readonly Func<Interactable, bool> _testValidInteractable;
            private readonly Func<Collider, bool> _testValidCollider;

            public ColliderInteractableCache()
            {
                _testValidInteractable = i => i != null;
                _testValidCollider = c => c != null && c.enabled && c.gameObject.activeInHierarchy;
            }

            public void GetTrackedResults(Pose originPose, IList<Result> results)
            {
                if (_interactableToColliders.Count == 0)
                {
                    return;
                }

                QueuePool<Interactable>.Get(out var invalidInteractables);
                QueuePool<Collider>.Get(out var invalidColliders);
                ListPool<Collider>.Get(out var validColliders);

                try
                {
                    foreach (var kvp in _interactableToColliders)
                    {
                        var interactable = kvp.Key;
                        if (!_testValidInteractable(interactable))
                        {
                            invalidInteractables.Enqueue(interactable);
                            continue;
                        }

                        validColliders.Clear();
                        foreach (var collider in kvp.Value)
                        {
                            if (_testValidCollider(collider))
                            {
                                validColliders.Add(collider);
                            }
                            else
                            {
                                invalidColliders.Enqueue(collider);
                            }
                        }

                        if (validColliders.Count > 0)
                        {
                            GrabPoseScore score = CollidersScore(originPose, validColliders,
                                out Vector3 hitPoint, out Vector3 hitNormal);
                            results.Add(new Result(interactable, originPose, hitPoint, hitNormal, score));
                        }
                        else
                        {
                            invalidInteractables.Enqueue(interactable);
                        }
                    }

                    while (invalidColliders.Count > 0)
                    {
                        RemoveCollider(invalidColliders.Dequeue());
                    }
                    while (invalidInteractables.Count > 0)
                    {
                        RemoveInteractable(invalidInteractables.Dequeue());
                    }
                }
                finally
                {
                    ListPool<Collider>.Release(validColliders);
                    QueuePool<Collider>.Release(invalidColliders);
                    QueuePool<Interactable>.Release(invalidInteractables);
                }
            }

            public void AddOrUpdate(Collider collider)
            {
                if (_colliderToInteractables.ContainsKey(collider))
                {
                    return;
                }

                HashSetPool<Interactable>.Get(out var interactables);
                _colliderToInteractables.Add(collider, interactables);
                InteractableDetectionUtils.ResolveColliderToInteractables(collider, interactables);

                foreach (var interactable in interactables)
                {
                    if (!_interactableToColliders.TryGetValue(interactable, out var colliderSet))
                    {
                        HashSetPool<Collider>.Get(out colliderSet);
                        _interactableToColliders.Add(interactable, colliderSet);
                    }
                    colliderSet.Add(collider);
                }
            }

            public void Remove(Collider collider)
            {
                RemoveCollider(collider);
            }

            public void Clear()
            {
                foreach (var collider in _colliderToInteractables)
                {
                    HashSetPool<Interactable>.Release(collider.Value);
                }
                _colliderToInteractables.Clear();
                foreach (var interactable in _interactableToColliders)
                {
                    HashSetPool<Collider>.Release(interactable.Value);
                }
                _interactableToColliders.Clear();
            }

            private void RemoveCollider(Collider collider)
            {
                if (!_colliderToInteractables.TryGetValue(collider, out var interactables))
                {
                    return;
                }

                foreach (var interactable in interactables)
                {
                    if (_interactableToColliders.TryGetValue(interactable, out var colliderSet))
                    {
                        colliderSet.Remove(collider);
                        if (colliderSet.Count == 0)
                        {
                            HashSetPool<Collider>.Release(colliderSet);
                            _interactableToColliders.Remove(interactable);
                        }
                    }
                }

                HashSetPool<Interactable>.Release(interactables);
                _colliderToInteractables.Remove(collider);
            }

            private void RemoveInteractable(Interactable interactable)
            {
                if (!_interactableToColliders.TryGetValue(interactable, out var colliderSet))
                {
                    return;
                }

                foreach (var collider in colliderSet)
                {
                    if (_colliderToInteractables.TryGetValue(collider, out var interactables))
                    {
                        interactables.Remove(interactable);
                        if (interactables.Count == 0)
                        {
                            HashSetPool<Interactable>.Release(interactables);
                            _colliderToInteractables.Remove(collider);
                        }
                    }
                }

                HashSetPool<Collider>.Release(colliderSet);
                _interactableToColliders.Remove(interactable);
            }

            private static GrabPoseScore CollidersScore(Pose origin, IReadOnlyList<Collider> colliders,
                out Vector3 hitPoint, out Vector3 hitNormal)
            {
                Vector3 position = origin.position;
                GrabPoseScore bestScore = GrabPoseScore.Max;
                GrabPoseScore score;
                Collider bestOutsideCollider = null;
                hitPoint = position;
                hitNormal = -origin.forward;
                for (int i = 0; i < colliders.Count; i++)
                {
                    Collider collider = colliders[i];
                    bool isPointInsideCollider = Collisions.IsPointWithinCollider(position, collider);
                    Vector3 measuringPoint = isPointInsideCollider ? collider.bounds.center
                        : collider.ClosestPoint(position);

                    score = new GrabPoseScore(position, measuringPoint,
                        isPointInsideCollider);

                    if (score.IsBetterThan(bestScore))
                    {
                        hitPoint = isPointInsideCollider ? position : measuringPoint;
                        bestOutsideCollider = isPointInsideCollider ? null : collider;
                        bestScore = score;
                    }
                }

                if (TryGetColliderNormal(bestOutsideCollider, position, hitPoint, out Vector3 normal))
                {
                    hitNormal = normal;
                }

                return bestScore;
            }

            private static bool TryGetColliderNormal(Collider collider, Vector3 position, Vector3 closestPoint,
                out Vector3 normal)
            {
                normal = Vector3.zero;
                if (collider == null)
                {
                    return false;
                }
                Vector3 offset = position - closestPoint;
                float distance = offset.sqrMagnitude;
                if (distance <= 0.000001f)
                {
                    return false;
                }

                // Extend past the closest point to tolerate surface-query rounding.
                if (collider.Raycast(new Ray(position, -offset.normalized), out RaycastHit hit, distance + 0.001f))
                {
                    normal = hit.normal;
                    return true;
                }

                return false;
            }
        }
    }
}
