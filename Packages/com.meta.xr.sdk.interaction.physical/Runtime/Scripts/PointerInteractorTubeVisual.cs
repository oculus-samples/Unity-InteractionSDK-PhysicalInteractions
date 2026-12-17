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
using UnityEngine;
using UnityEngine.Serialization;

namespace Meta.XR.Interaction
{
    /// <summary>
    /// Renders a curved tube from a pointer interactor's origin pose to its target pose while hovering.
    /// </summary>
    public class PointerInteractorTubeVisual : MonoBehaviour
    {
        private const int _minLinePoints = 2;
        private const float _minTubeLength = 0.00001f;
        private const float _minSegmentLengthSqr = 0.000000000001f;

        [SerializeField]
        private Interactor _pointerInteractor;

        [SerializeField, Optional]
        private Transform _origin;

        [SerializeField]
        private TubeRenderer _tubeRenderer;

        [SerializeField]
        private float _visualOffset = 0.07f;

        [SerializeField, Min(_minLinePoints)]
        private int _numLinePoints = 20;

        private Vector3[] _linePoints;
        private TubePoint[] _tubePoints;
        private bool _started;

        /// <summary>
        /// The forward distance from the pointer origin pose where the tube begins.
        /// </summary>
        public float VisualOffset
        {
            get => _visualOffset;
            set => _visualOffset = value;
        }

        /// <summary>
        /// The number of points sampled along the curve. Values below two are clamped.
        /// </summary>
        public int NumLinePoints
        {
            get => _numLinePoints;
            set
            {
                _numLinePoints = Mathf.Max(_minLinePoints, value);
                if (_started)
                {
                    EnsureBuffers();
                }
            }
        }

        protected virtual void Start()
        {
            this.BeginStart(ref _started);
            this.AssertField(_pointerInteractor, nameof(_pointerInteractor));
            this.AssertField(_tubeRenderer, nameof(_tubeRenderer));
            EnsureBuffers();
            _tubeRenderer.Hide();
            this.EndStart(ref _started);
        }

        protected virtual void OnEnable()
        {
            if (_started)
            {
                _pointerInteractor.WhenPostprocessed += HandlePostprocessed;
                _pointerInteractor.WhenStateChanged += HandleStateChanged;
            }
        }

        protected virtual void OnDisable()
        {
            if (_started)
            {
                _pointerInteractor.WhenPostprocessed -= HandlePostprocessed;
                _pointerInteractor.WhenStateChanged -= HandleStateChanged;
            }

            if (_tubeRenderer != null)
            {
                _tubeRenderer.Hide();
            }
        }

        private void HandlePostprocessed()
        {
            if (_pointerInteractor.State != InteractorState.Hover)
            {
                _tubeRenderer.Hide();
                return;
            }

            UpdateTube();
        }

        private void HandleStateChanged(InteractorStateChangeArgs args)
        {
            if (args.NewState != InteractorState.Hover)
            {
                _tubeRenderer.Hide();
            }
        }

        private void UpdateTube()
        {
            EnsureBuffers();

            Pose originPose = _origin != null ? _origin.GetPose() : _pointerInteractor.PointerOriginPose;
            Vector3 direction = originPose.rotation * Vector3.forward;
            Vector3 start = originPose.position + direction * _visualOffset;
            Vector3 end = _pointerInteractor.PointerTargetPose.position;
            Vector3 middle = start + direction * Vector3.Distance(start, end) * 0.5f;

            for (int i = 0; i < _linePoints.Length; i++)
            {
                float t = i / (_linePoints.Length - 1f);
                _linePoints[i] = EvaluateBezier(start, middle, end, t);
            }

            if (!InitializeTubePoints())
            {
                _tubeRenderer.Hide();
                return;
            }

            _tubeRenderer.RenderTube(_tubePoints, Space.World);
        }

        private bool InitializeTubePoints()
        {
            float totalLength = 0f;
            Vector3 firstValidDirection = Vector3.zero;

            for (int i = 1; i < _linePoints.Length; i++)
            {
                Vector3 segment = _linePoints[i] - _linePoints[i - 1];
                float segmentLength = segment.magnitude;
                totalLength += segmentLength;
                if (!IsFinite(segment) || !IsFinite(totalLength))
                {
                    return false;
                }

                if (firstValidDirection.sqrMagnitude <= _minSegmentLengthSqr
                    && segment.sqrMagnitude > _minSegmentLengthSqr)
                {
                    firstValidDirection = segment;
                }
            }

            if (totalLength <= _minTubeLength
                || firstValidDirection.sqrMagnitude <= _minSegmentLengthSqr)
            {
                return false;
            }

            float cumulativeLength = 0f;
            Vector3 lastValidDirection = firstValidDirection;
            for (int i = 0; i < _linePoints.Length; i++)
            {
                if (i > 0)
                {
                    Vector3 segment = _linePoints[i] - _linePoints[i - 1];
                    float segmentLength = segment.magnitude;
                    cumulativeLength += segmentLength;
                    if (segment.sqrMagnitude > _minSegmentLengthSqr)
                    {
                        lastValidDirection = segment;
                    }
                }

                _tubePoints[i].position = _linePoints[i];
                _tubePoints[i].rotation = Quaternion.LookRotation(lastValidDirection);
                _tubePoints[i].relativeLength = cumulativeLength / totalLength;
            }

            return true;
        }

        private void EnsureBuffers()
        {
            int pointCount = Mathf.Max(_minLinePoints, _numLinePoints);
            _numLinePoints = pointCount;
            if (_linePoints == null || _linePoints.Length != pointCount)
            {
                _linePoints = new Vector3[pointCount];
                _tubePoints = new TubePoint[pointCount];
            }
        }

        private static Vector3 EvaluateBezier(Vector3 start, Vector3 middle, Vector3 end, float t)
        {
            t = Mathf.Clamp01(t);
            float oneMinusT = 1f - t;
            return (oneMinusT * oneMinusT * start)
                + (2f * oneMinusT * t * middle)
                + (t * t * end);
        }

        private static bool IsFinite(Vector3 value)
        {
            return IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z);
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        #region Inject

        /// <summary>
        /// Sets all required dependencies for <see cref="PointerInteractorTubeVisual"/>.
        /// </summary>
        public void InjectAllPointerInteractorTubeVisual(Interactor pointerInteractor,
            TubeRenderer tubeRenderer)
        {
            InjectPointerInteractor(pointerInteractor);
            InjectTubeRenderer(tubeRenderer);
        }

        /// <summary>
        /// Sets the pointer interactor that supplies the origin pose, target pose, and interaction state.
        /// </summary>
        public void InjectPointerInteractor(Interactor pointerInteractor)
        {
            _pointerInteractor = pointerInteractor;
        }

        /// <summary>
        /// Sets the renderer used to draw the sampled tube.
        /// </summary>
        public void InjectTubeRenderer(TubeRenderer tubeRenderer)
        {
            _tubeRenderer = tubeRenderer;
        }

        /// <summary>
        /// Sets the optional origin for the tube.
        /// If null, the Interactor Origin Pose will be used
        /// </summary>
        public void InjectOptionalOrigin(Transform origin)
        {
            _origin = origin;
        }
        #endregion
    }
}
