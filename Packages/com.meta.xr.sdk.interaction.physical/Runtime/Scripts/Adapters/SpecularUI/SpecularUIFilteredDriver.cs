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
using UnityEngine.UI;
#if ISDK_SPECULAR_UI_LEGACY_NAMES
using SpecularUIHighlightController = Oculus.Interaction.Samples.GazeHighlightController;
#else
using SpecularUIHighlightController = Oculus.Interaction.Samples.SpecularUIHighlightController;
#endif

namespace Meta.XR.Interaction.Adapters.SpecularUI
{
    /// <summary>
    /// Drives one Unity UI control's <see cref="SpecularUIHighlightController"/> from the hovers of
    /// interactors that an <see cref="IInteractionFilter"/> accepts, for example only interactors tagged
    /// Gaze. Attach it as part of the control's highlight prefab; no canvas- or scene-level router is
    /// required.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Hover and cursor.</b> Selectable enter and exit come from
    /// <see cref="PointableCanvasModule.WhenHoverStarted"/> and <see cref="PointableCanvasModule.WhenHoverEnded"/>,
    /// so targeting follows the canvas' own hit testing. The canvas' high-frequency pointer stream is
    /// observed only while an accepted pointer hovers this control, to avoid a per-frame callback on every
    /// control in the canvas. The highlight is on while at least one accepted pointer hovers the control.
    /// </para>
    /// <para>
    /// <b>Identifying the interactor.</b> The filter is asked about the hovering pointer's id. That id is a
    /// v2 interactor's <see cref="UniqueId"/> when the canvas receives its events through a v2
    /// <see cref="PointableElementConnection"/>, so a tag filter finds the interactor's tags through
    /// <see cref="UniqueId"/> as an <see cref="IInteractionTagSource"/>. Pointer ids from v1 interactors are
    /// not registered with <see cref="UniqueId"/>, so tag filters do not accept them; negative ids are
    /// never accepted.
    /// </para>
    /// <para>
    /// <b>One decision per hover.</b> The filter is asked once, when a pointer starts hovering the control.
    /// That pointer is tracked until its hover ends, even if the filter's answer changes in the meantime.
    /// </para>
    /// </remarks>
    [DisallowMultipleComponent]
    [Experimental]
    public class SpecularUIFilteredDriver : MonoBehaviour
    {
        [SerializeField, Optional, Tooltip("The highlighted control. When unset, the nearest parent " +
                                          "Selectable is used.")]
        private Selectable _selectable;

        [SerializeField, Tooltip("The highlight controller driven by accepted hovers. When unset, the one " +
                                 "on this GameObject is used.")]
        private SpecularUIHighlightController _highlightController;

        [Tooltip("Which hovering interactors drive the highlight. Unfiltered accepts every " +
                 "interactor.")]
        [SerializeField]
        private InteractionFilter _filter = new InteractionFilter();

        [SerializeField, Interface(typeof(IActiveState)), Optional]
        [Tooltip("When set, the highlight responds only while this state is active.")]
        private UnityEngine.Object _activeState;
        private IActiveState ActiveState { get; set; }

        private readonly HashSet<int> _hoveringPointers = new HashSet<int>();
        private IPointableCanvas _observingCanvas = null;
        protected bool _started = false;

        /// <summary>
        /// Which hovering interactors drive the highlight.
        /// </summary>
        public InteractionFilter Filter => _filter;

        protected virtual void Awake()
        {
            ActiveState = _activeState as IActiveState;
        }

        protected virtual void Start()
        {
            this.BeginStart(ref _started);
            if (_selectable == null)
            {
                _selectable = GetComponentInParent<Selectable>(true);
            }
            if (_highlightController == null)
            {
                _highlightController = GetComponent<SpecularUIHighlightController>();
            }

            this.AssertField(_selectable, nameof(_selectable));
            this.AssertField(_highlightController, nameof(_highlightController));
            this.AssertIsTrue(_filter.IsValid,
                "Filter is Custom, but no filter is assigned, so nothing drives the highlight.");
            if (_activeState != null)
            {
                this.AssertField(ActiveState, nameof(ActiveState));
            }
            this.EndStart(ref _started);
        }

        protected virtual void OnEnable()
        {
            if (_started)
            {
                PointableCanvasModule.WhenHoverStarted += HandleHoverStarted;
                PointableCanvasModule.WhenHoverEnded += HandleHoverEnded;
            }
        }

        protected virtual void OnDisable()
        {
            if (_started)
            {
                PointableCanvasModule.WhenHoverStarted -= HandleHoverStarted;
                PointableCanvasModule.WhenHoverEnded -= HandleHoverEnded;
                ClearHover();
            }
        }

        protected virtual void Update()
        {
            if (_hoveringPointers.Count > 0 && ActiveState != null && !ActiveState.Active)
            {
                ClearHover();
            }
        }

        protected virtual void Reset()
        {
            _selectable = GetComponentInParent<Selectable>(true);
            _highlightController = GetComponent<SpecularUIHighlightController>();
        }

        private void HandleHoverStarted(PointableCanvasEventArgs args)
        {
            if (!args.PointerId.HasValue || args.PointableCanvas == null ||
                !IsOwnSelectable(args.Hovered) || (ActiveState != null && !ActiveState.Active) ||
                !Accepts(args.PointerId.Value))
            {
                return;
            }

            if (_hoveringPointers.Add(args.PointerId.Value) && _hoveringPointers.Count == 1)
            {
                SetPointableCanvas(args.PointableCanvas);
                _highlightController.Hover(true);
            }
        }

        private void HandleHoverEnded(PointableCanvasEventArgs args)
        {
            if (args.PointerId.HasValue && IsOwnSelectable(args.Hovered))
            {
                RemovePointer(args.PointerId.Value);
            }
        }

        private bool Accepts(int pointerId)
        {
            return pointerId >= 0 && _filter.Accepts((ulong)pointerId);
        }

        // The module reports the nearest ISelectHandler, which may be a non-Selectable child of this
        // control, such as a generated EventTrigger blocker. Resolving to the owning Selectable keeps hover
        // and unhover symmetric and stops nested Selectables matching here.
        private bool IsOwnSelectable(GameObject hovered)
        {
            if (hovered == null) return false;
            if (hovered == _selectable.gameObject) return true;
            return hovered.transform.IsChildOf(_selectable.transform) &&
                   hovered.GetComponentInParent<Selectable>() == _selectable;
        }

        private void HandlePointerEventRaised(PointerEvent evt)
        {
            if (!_hoveringPointers.Contains(evt.Identifier))
            {
                return;
            }

            switch (evt.Type)
            {
                case PointerEventType.Hover:
                case PointerEventType.Move:
                case PointerEventType.Select:
                    _highlightController.SetCursorPosition(evt.Pose.position);
                    break;
                case PointerEventType.Unhover:
                case PointerEventType.Cancel:
                    RemovePointer(evt.Identifier);
                    break;
            }
        }

        private void RemovePointer(int pointerId)
        {
            if (_hoveringPointers.Remove(pointerId) && _hoveringPointers.Count == 0)
            {
                ClearPointableCanvas();
                _highlightController.Hover(false);
            }
        }

        private void ClearHover()
        {
            ClearPointableCanvas();
            _hoveringPointers.Clear();
            if (_highlightController != null)
            {
                _highlightController.Hover(false);
            }
        }

        private void SetPointableCanvas(IPointableCanvas pointableCanvas)
        {
            if (_observingCanvas == pointableCanvas)
            {
                return;
            }
            ClearPointableCanvas();
            _observingCanvas = pointableCanvas;
            pointableCanvas.WhenPointerEventRaised += HandlePointerEventRaised;
        }

        private void ClearPointableCanvas()
        {
            if (_observingCanvas == null)
            {
                return;
            }
            _observingCanvas.WhenPointerEventRaised -= HandlePointerEventRaised;
            _observingCanvas = null;
        }

        #region Inject

        public void InjectAllSpecularUIFilteredDriver(Selectable selectable,
            SpecularUIHighlightController highlightController, IInteractionFilter filter)
        {
            InjectSelectable(selectable);
            InjectHighlightController(highlightController);
            InjectFilter(filter);
        }

        public void InjectSelectable(Selectable selectable)
        {
            _selectable = selectable;
        }

        public void InjectHighlightController(SpecularUIHighlightController highlightController)
        {
            _highlightController = highlightController;
        }

        /// <summary>
        /// Sets the filter, as <see cref="InteractionFilter.Set"/> does. Takes effect from the next hover;
        /// pointers already hovering are not affected.
        /// </summary>
        public void InjectFilter(IInteractionFilter filter)
        {
            _filter.Set(filter);
        }

        public void InjectOptionalActiveState(IActiveState activeState)
        {
            ActiveState = activeState;
            _activeState = activeState as UnityEngine.Object;
        }

        #endregion
    }
}
