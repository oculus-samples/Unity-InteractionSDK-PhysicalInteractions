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
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Pool;

#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Meta.XR.Interaction.Detectors
{
    public class ConecastDetector : Conecaster, IInteractableProvider,
        ICandidateProvider
    {
        public readonly struct Result
        {
            public readonly Interactable Interactable;
            public readonly ulong TargetId;
            public readonly ConecastHit Hit;

            public Result(Interactable interactable, ulong targetId, ConecastHit hit)
            {
                Interactable = interactable;
                TargetId = targetId;
                Hit = hit;
            }
        }

        private class RootTarget : IConecastTarget
        {
            public static RootTarget GetPooled() => _pool.Get();
            public static void ReleasePooled(RootTarget obj) => _pool.Release(obj);
            private static ObjectPool<RootTarget> _pool = new(() => new(), null,
                (o) =>
                {
                    o.Interactable = null;
                    o.Target = null;
                });

            public Interactable Interactable { get; set; }
            public IConecastTarget Target { get; set; }

            ulong IConecastTarget.Id => Target.Id;

            bool IConecastTarget.TryConecast(in Cone cone, out Vector3 hitPoint, out Vector3 surfaceNormal) =>
                Target.TryConecast(cone, out hitPoint, out surfaceNormal);

            bool IConecastTarget.TryGetChildren(IList<IConecastTarget> children) =>
                Target.TryGetChildren(children);
        }

        [SerializeField]
        [Optional]
        private Transform _coneOrigin;

        [SerializeField, Min(1), Tooltip("Number of capsule segments used to approximate " +
            "the cone volume. More segments = tighter fit, fewer false positives, but more " +
            "overlap queries per frame.")]
        private int _capsuleSegments = 5;

        [SerializeField, Tooltip("Physics layers to include in the broad-phase query.")]
        private LayerMask _layerMask = ~0;

        private static readonly ObjectPool<ColliderListTarget> _colliderTargetPool =
            new(() => new(), null, target => target.Clear());

        private Collider[] _overlapBuffer = new Collider[64];
        private readonly HashSet<Collider> _hitColliders = new();
        private readonly List<Result> _results = new();
        private bool _needsResultsUpdate = true;

        public Transform ConeOrigin => _coneOrigin != null ? _coneOrigin : transform;

        public LayerMask LayerMask
        {
            get => _layerMask;
            set => _layerMask = value;
        }

        public int CapsuleSegments
        {
            get => _capsuleSegments;
            set => _capsuleSegments = value;
        }

        public void GetResults(IList<Result> results)
        {
            UpdateResults();
            foreach (var result in _results)
            {
                results.Add(result);
            }
        }

        #region IInteractableProvider

        void IInteractableProvider.GetInteractables(IList<Interactable> interactables, Predicate<Interactable> filter)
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

        #endregion // IInteractableProvider

        #region ICandidateProvider

        void ICandidateProvider.GetCandidates(
            Func<CandidateData> factory,
            Predicate<Interactable> filter,
            IList<CandidateData> candidates)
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
                candidate.HitPointWorld = result.Hit.HitPointWorld;
                candidate.HitNormalWorld = result.Hit.HitNormalWorld;
                candidate.OriginPoseWorld = new Pose(
                    result.Hit.Cone.Origin, Quaternion.LookRotation(result.Hit.Cone.Direction));

                candidates.Add(candidate);
            }
        }

        #endregion // ICandidateProvider

        protected virtual void FixedUpdate()
        {
            _results.Clear();
            _hitColliders.Clear();
            DoBroadPhasePass();
            _needsResultsUpdate = true;
        }

        private void UpdateResults()
        {
            if (!_needsResultsUpdate)
            {
                return;
            }
            _needsResultsUpdate = false;

            HashSetPool<Interactable>.Get(out var resolved);
            DictionaryPool<Interactable, ColliderListTarget>.Get(out var colliderTargets);
            ListPool<RootTarget>.Get(out var targets);
            DictionaryPool<ulong, RootTarget>.Get(out var map);

            // Group the broad-phase colliders by the interactables they resolve to
            foreach (var collider in _hitColliders)
            {
                resolved.Clear();
                InteractableDetectionUtils.ResolveColliderToInteractables(collider, resolved);
                foreach (var interactable in resolved)
                {
                    if (!colliderTargets.TryGetValue(interactable, out var colliderTarget))
                    {
                        colliderTarget = _colliderTargetPool.Get();
                        colliderTarget.Id = interactable.Id;
                        colliderTarget.Transform = interactable.transform;
                        colliderTargets.Add(interactable, colliderTarget);
                    }
                    colliderTarget.Colliders.Add(collider);
                }
            }

            // Use each interactable's enabled IConecastTarget, or else its broad-phase colliders
            foreach (var entry in colliderTargets)
            {
                Interactable interactable = entry.Key;
                if (!interactable.isActiveAndEnabled)
                {
                    continue;
                }

                IConecastTarget conecastTarget = GetConecastTargetOverride(interactable) ?? entry.Value;
                var target = RootTarget.GetPooled();
                target.Interactable = interactable;
                target.Target = conecastTarget;
                map.Add(((IConecastTarget)target).Id, target);
                targets.Add(target);
            }

            Conecast(ConeOrigin.GetPose(), targets);

            var conecastResults = GetResults();
            foreach (var conecastResult in conecastResults)
            {
                _results.Add(new Result(
                    map[conecastResult.RootId].Interactable,
                    conecastResult.TargetId,
                    conecastResult.Hit)
                );
            }
            foreach (var target in targets)
            {
                RootTarget.ReleasePooled(target);
            }
            foreach (var colliderTarget in colliderTargets.Values)
            {
                _colliderTargetPool.Release(colliderTarget);
            }

            DictionaryPool<ulong, RootTarget>.Release(map);
            ListPool<RootTarget>.Release(targets);
            DictionaryPool<Interactable, ColliderListTarget>.Release(colliderTargets);
            HashSetPool<Interactable>.Release(resolved);
        }

        /// <summary>
        /// The first enabled <see cref="IConecastTarget"/> on the interactable's GameObject, which
        /// overrides conecasting against its colliders, or null if there is none.
        /// </summary>
        private static IConecastTarget GetConecastTargetOverride(Interactable interactable)
        {
            ListPool<IConecastTarget>.Get(out var conecastTargets);
            try
            {
                interactable.GetComponents(conecastTargets);
                foreach (var conecastTarget in conecastTargets)
                {
                    if (conecastTarget is not Behaviour behaviour || behaviour.isActiveAndEnabled)
                    {
                        return conecastTarget;
                    }
                }
                return null;
            }
            finally
            {
                ListPool<IConecastTarget>.Release(conecastTargets);
            }
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            _results.Clear();
            _hitColliders.Clear();
            _needsResultsUpdate = false;
        }

        /// <summary>
        /// Queries a chain of capsules along the cone axis using OverlapCapsuleNonAlloc.
        /// Each capsule's radius matches the cone's radius at the far end of its segment,
        /// guaranteeing the union of capsules fully contains the cone volume.
        /// </summary>
        private void DoBroadPhasePass()
        {
            var origin = ConeOrigin.position;
            var direction = ConeOrigin.forward;
            float tanAngle = Mathf.Tan(ConeAngle * Mathf.Deg2Rad);
            float segmentLength = ConeLength / _capsuleSegments;

            for (int i = 0; i < _capsuleSegments; i++)
            {
                float dStart = i * segmentLength;
                float dEnd = (i + 1) * segmentLength;
                float radius = dEnd * tanAngle;

                var p0 = origin + direction * dStart;
                var p1 = origin + direction * dEnd;

                int hitCount = OverlapCapsuleGrow(p0, p1, radius);

                for (int j = 0; j < hitCount; j++)
                {
                    _hitColliders.Add(_overlapBuffer[j]);
                }
            }
        }

        private int OverlapCapsuleGrow(Vector3 point0, Vector3 point1, float radius)
        {
            int hitCount;
            while (true)
            {
                hitCount = Physics.OverlapCapsuleNonAlloc(
                    point0, point1, radius, _overlapBuffer, _layerMask, QueryTriggerInteraction.Collide);

                if (hitCount < _overlapBuffer.Length)
                {
                    return hitCount;
                }

                Array.Resize(ref _overlapBuffer, _overlapBuffer.Length * 2);
            }
        }

        #region Inject

        public void InjectAllConecastDetector(Transform coneOrigin)
        {
            InjectConeOrigin(coneOrigin);
        }

        public void InjectConeOrigin(Transform coneOrigin)
        {
            _coneOrigin = coneOrigin;
        }

        #endregion


#if UNITY_EDITOR
        [CustomEditor(typeof(ConecastDetector))]
        public class ConecastDetectorEditor : Editor
        {
            void OnSceneGUI()
            {
                var detector = (ConecastDetector)target;

                var color = Color.cyan;
                color.a = 0.2f;
                Handles.color = color;

                if (detector.ConeAngle < float.Epsilon)
                {
                    Handles.DrawLine(detector.ConeOrigin.position, detector.ConeOrigin.position + detector.ConeOrigin.forward * detector.ConeLength);
                    return;
                }

                var origin = detector.ConeOrigin.position;
                var direction = detector.ConeOrigin.forward;
                float tanAngle = Mathf.Tan(detector.ConeAngle * Mathf.Deg2Rad);
                float segmentLength = detector.ConeLength / detector._capsuleSegments;

                for (int i = 0; i < detector._capsuleSegments; i++)
                {
                    float dStart = i * segmentLength;
                    float dEnd = (i + 1) * segmentLength;
                    float radius = dEnd * tanAngle;

                    var p0 = origin + direction * dStart;
                    var p1 = origin + direction * dEnd;

                    Handles.DrawWireDisc(p0, direction, radius);
                    Handles.DrawWireDisc(p1, direction, radius);
                    Handles.DrawWireArc(p0, detector.ConeOrigin.up, detector.ConeOrigin.right, 180, radius);
                    Handles.DrawWireArc(p1, detector.ConeOrigin.up, -detector.ConeOrigin.right, 180, radius);
                    Handles.DrawLine(p0 + (detector.ConeOrigin.right * radius), p1 + (detector.ConeOrigin.right * radius));
                    Handles.DrawLine(p0 - (detector.ConeOrigin.right * radius), p1 - (detector.ConeOrigin.right * radius));

                    Handles.DrawWireArc(p0, detector.ConeOrigin.right, -detector.ConeOrigin.up, 180, radius);
                    Handles.DrawWireArc(p1, detector.ConeOrigin.right, detector.ConeOrigin.up, 180, radius);
                    Handles.DrawLine(p0 + (detector.ConeOrigin.up * radius), p1 + (detector.ConeOrigin.up * radius));
                    Handles.DrawLine(p0 - (detector.ConeOrigin.up * radius), p1 - (detector.ConeOrigin.up * radius));

                    if (i == detector._capsuleSegments - 1)
                    {
                        color.a = 1f;
                        Handles.color = color;

                        // Draw solid cone
                        Handles.DrawWireDisc(p1, direction, radius);
                        Handles.DrawLine(origin, p1 + (detector.ConeOrigin.up * radius));
                        Handles.DrawLine(origin, p1 - (detector.ConeOrigin.up * radius));
                        Handles.DrawLine(origin, p1 + (detector.ConeOrigin.right * radius));
                        Handles.DrawLine(origin, p1 - (detector.ConeOrigin.right * radius));
                    }
                }
            }
        }
#endif
    }
}
