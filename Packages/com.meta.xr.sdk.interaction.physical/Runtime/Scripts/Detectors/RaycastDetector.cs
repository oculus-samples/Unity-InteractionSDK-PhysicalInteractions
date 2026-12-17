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

namespace Meta.XR.Interaction.Detectors
{
    public class RaycastDetector : MonoBehaviour, IInteractableProvider,
        ICandidateProvider
    {
        public struct Result
        {
            public readonly Interactable Interactable;
            public readonly Pose Origin;
            public readonly RaycastHit Hit;

            public Result(Pose originWorld, Interactable interactable, RaycastHit hit)
            {
                Origin = originWorld;
                Interactable = interactable;
                Hit = hit;
            }
        }

        [SerializeField]
        [Optional]
        private Transform _rayOrigin;

        [SerializeField]
        [Min(0f)]
        private float _maxRayLength = 10f;

        [SerializeField, Tooltip("Physics layers to include in the broad-phase query.")]
        private LayerMask _layerMask = ~0;

        private List<Result> _results = new();
        private RaycastHit[] _raycastBuffer = new RaycastHit[64];
        private int _raycastHitCount = 0;
        private Pose _lastRaycastPose;
        private bool _needsResultsUpdate = true;

        private Comparison<Result> _resultComparer = (result1, result2) =>
            result1.Hit.distance.CompareTo(result2.Hit.distance);

        public float MaxRayLength
        {
            get => _maxRayLength;
            set => _maxRayLength = Mathf.Max(0f, value);
        }

        public LayerMask LayerMask
        {
            get => _layerMask;
            set => _layerMask = value;
        }

        public Transform RayOrigin => _rayOrigin != null ? _rayOrigin : transform;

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
                candidate.HitPointWorld = result.Hit.point;
                candidate.HitNormalWorld = result.Hit.normal;
                candidate.OriginPoseWorld = _lastRaycastPose;

                candidates.Add(candidate);
            }
        }

        #endregion // ICandidateProvider

        public void GetResults(IList<Result> results)
        {
            UpdateResults();
            foreach (var result in _results)
            {
                results.Add(result);
            }
        }

        public void GetInteractables(IList<Interactable> results, Predicate<Interactable> filter = null)
        {
            UpdateResults();
            foreach (var result in _results)
            {
                if (filter == null || filter(result.Interactable))
                {
                    results.Add(result.Interactable);
                }
            }
        }

        protected virtual void FixedUpdate()
        {
            _results.Clear();
            Raycast();
            _needsResultsUpdate = true;
        }

        private void Raycast()
        {
            _lastRaycastPose = RayOrigin.GetPose();
            _raycastHitCount = 0;
            while (true)
            {
                _raycastHitCount = Physics.RaycastNonAlloc(
                    _lastRaycastPose.position, _lastRaycastPose.forward, _raycastBuffer, _maxRayLength,
                    _layerMask, QueryTriggerInteraction.Collide);

                if (_raycastHitCount < _raycastBuffer.Length)
                {
                    break;
                }

                Array.Resize(ref _raycastBuffer, _raycastBuffer.Length * 2);
            }
        }

        private void UpdateResults()
        {
            if (!_needsResultsUpdate)
            {
                return;
            }
            _needsResultsUpdate = false;

            HashSetPool<Interactable>.Get(out var interactablesPerCollider);
            DictionaryPool<Interactable, RaycastHit>.Get(out var map);

            for (int i = 0; i < _raycastHitCount; i++)
            {
                interactablesPerCollider.Clear();

                var hit = _raycastBuffer[i];
                if (hit.collider == null) continue;
                InteractableDetectionUtils.ResolveColliderToInteractables(
                    hit.collider, interactablesPerCollider);

                foreach (var interactable in interactablesPerCollider)
                {
                    if (!map.ContainsKey(interactable) || map[interactable].distance > hit.distance)
                    {
                        // Update interactable with closest hit
                        map[interactable] = hit;
                    }
                }
            }

            foreach (var kvp in map)
            {
                _results.Add(new Result(_lastRaycastPose, kvp.Key, kvp.Value));
            }

            _results.Sort(_resultComparer);

            DictionaryPool<Interactable, RaycastHit>.Release(map);
            HashSetPool<Interactable>.Release(interactablesPerCollider);
        }

        protected virtual void OnDisable()
        {
            _results.Clear();
            _needsResultsUpdate = false;
            _raycastHitCount = 0;
        }


        #region Inject

        public void InjectAllConecastDetector(Transform rayOrigin)
        {
            InjectRayOrigin(rayOrigin);
        }

        public void InjectRayOrigin(Transform rayOrigin)
        {
            _rayOrigin = rayOrigin;
        }

        #endregion
    }
}
