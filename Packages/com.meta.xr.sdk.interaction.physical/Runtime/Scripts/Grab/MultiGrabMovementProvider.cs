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
using UnityEngine;

namespace Meta.XR.Interaction.Grab
{
    /// <summary>
    /// Preserves a single grab anchor and coordinates a shared manipulation center for multiple
    /// selecting points. Recaptures the centroid offset when the grabbing set changes.
    /// </summary>
    [DisallowMultipleComponent]
    public class MultiGrabMovementProvider : MonoBehaviour, IMovementProvider
    {
        [SerializeField]
        [Tooltip("Pointable receiving grab pointer events.")]
        private PointableElement _pointable;

        [SerializeField, Optional]
        [Tooltip("Multi-grab center. Defaults to the pointable transform.")]
        private Transform _center = null;

        private readonly Dictionary<int, MultiGrabMovement> _selectingMovements = new();
        private MultiGrabMovement _pendingMovement;
        private Vector3 _offset;
        private int _selectingCount;
        private bool _refreshingSelectingPoint;
        protected bool _started = false;

        protected virtual void Start()
        {
            this.BeginStart(ref _started);
            this.AssertField(_pointable, nameof(_pointable));
            _selectingCount = _pointable.SelectingPointsCount;
            this.EndStart(ref _started);
        }

        protected virtual void OnEnable()
        {
            if (_started)
            {
                _pointable.WhenPointerEventRaised += HandlePointerEvent;
            }
        }

        protected virtual void OnDisable()
        {
            if (_started)
            {
                _pointable.WhenPointerEventRaised -= HandlePointerEvent;
            }
            _selectingMovements.Clear();
            _pendingMovement = null;
            _offset = Vector3.zero;
            _selectingCount = 0;
        }

        public IMovement CreateMovement()
        {
            _pendingMovement = new MultiGrabMovement(this);
            return _pendingMovement;
        }

        private void HandlePointerEvent(PointerEvent evt)
        {
            if (_refreshingSelectingPoint)
            {
                return;
            }

            switch (evt.Type)
            {
                case PointerEventType.Select:
                    MultiGrabMovement selectedMovement = _pendingMovement;
                    if (selectedMovement != null)
                    {
                        selectedMovement.Data = evt.Data;
                        _selectingMovements[evt.Identifier] = selectedMovement;
                        _pendingMovement = null;
                    }
                    RebaseSelectingPoints(selectedMovement);
                    break;
                case PointerEventType.Move:
                    if (_selectingMovements.TryGetValue(evt.Identifier, out MultiGrabMovement movedMovement))
                    {
                        movedMovement.Data = evt.Data;
                    }
                    break;
                case PointerEventType.Unselect:
                case PointerEventType.Cancel:
                    _selectingMovements.Remove(evt.Identifier);
                    if (_selectingCount != _pointable.SelectingPointsCount)
                    {
                        RebaseSelectingPoints();
                    }
                    break;
            }
        }

        private Vector3 GetSelectingOffset(int selectingCount, MultiGrabMovement additionalMovement = null)
        {
            int movementCount = _selectingMovements.Count + (additionalMovement != null ? 1 : 0);
            if (selectingCount < 2 || movementCount == 0)
            {
                return Vector3.zero;
            }

            Vector3 sum = additionalMovement != null ? additionalMovement.Origin.position : Vector3.zero;
            foreach (MultiGrabMovement movement in _selectingMovements.Values)
            {
                sum += movement.Origin.position;
            }
            Vector3 center = _center != null ? _center.position : _pointable.transform.position;
            return center - sum / movementCount;
        }

        private void RebaseSelectingPoints(MultiGrabMovement selectedMovement = null)
        {
            _selectingCount = _pointable.SelectingPointsCount;
            _offset = GetSelectingOffset(_selectingCount);

            List<PointerEvent> selectingPoints = new(_selectingMovements.Count);
            foreach (var selectingMovement in _selectingMovements)
            {
                if (selectingMovement.Value == selectedMovement)
                {
                    continue;
                }
                selectingMovement.Value.Rebase();
                selectingPoints.Add(new PointerEvent(selectingMovement.Key,
                    PointerEventType.Select, selectingMovement.Value.Pose, selectingMovement.Value.Data));
            }
            foreach (PointerEvent selectingPoint in selectingPoints)
            {
                RefreshSelectingPoint(selectingPoint.Identifier, selectingPoint.Pose, selectingPoint.Data);
            }
        }

        private void RefreshSelectingPoint(int identifier, Pose pose, object data)
        {
            _refreshingSelectingPoint = true;
            try
            {
                _pointable.ProcessPointerEvent(new PointerEvent(identifier, PointerEventType.Unselect, pose, data));
                _pointable.ProcessPointerEvent(new PointerEvent(identifier, PointerEventType.Select, pose, data));
            }
            finally
            {
                _refreshingSelectingPoint = false;
            }
        }

        /// <summary>
        /// Resolves one selecting pointer's pose using the provider's current grab configuration.
        /// </summary>
        private sealed class MultiGrabMovement : IMovement
        {
            private readonly MultiGrabMovementProvider _provider;
            private readonly MoveFromTargetAtAnchor _anchor = new();

            public Pose Origin { get; private set; } = Pose.identity;
            public Pose Pose { get; private set; } = Pose.identity;
            public object Data { get; set; }
            public bool Stopped => true;

            public MultiGrabMovement(MultiGrabMovementProvider provider)
            {
                _provider = provider;
            }

            public void StopAndSetPose(Pose source)
            {
                _anchor.StopAndSetPose(source);
                Pose = source;
            }

            public void MoveTo(Pose target)
            {
                _anchor.MoveTo(target);
                Origin = target;
                UpdatePose();
            }

            public void UpdateTarget(Pose target)
            {
                Origin = target;
                if (_provider._selectingCount < 2)
                {
                    _anchor.UpdateTarget(target);
                }
                UpdatePose();
            }

            public void Rebase()
            {
                if (_provider._selectingCount < 2)
                {
                    _anchor.StopAndSetPose(Pose);
                    _anchor.MoveTo(Origin);
                }
                UpdatePose();
            }

            private void UpdatePose()
            {
                int selectingCount = _provider._selectingCount;
                Vector3 offset = _provider._offset;
                if (this == _provider._pendingMovement)
                {
                    selectingCount = _provider._pointable.SelectingPointsCount + 1;
                    offset = _provider.GetSelectingOffset(selectingCount, this);
                }
                Pose = selectingCount >= 2
                    ? new Pose(Origin.position + offset, Origin.rotation)
                    : _anchor.Pose;
            }

            public void Tick()
            {
            }
        }

        #region Inject

        public void InjectAllMultiGrabMovementProvider(PointableElement pointable)
        {
            InjectPointable(pointable);
        }

        public void InjectPointable(PointableElement pointable)
        {
            _pointable = pointable;
        }

        public void InjectOptionalCenter(Transform center)
        {
            _center = center;
        }

        #endregion
    }
}
