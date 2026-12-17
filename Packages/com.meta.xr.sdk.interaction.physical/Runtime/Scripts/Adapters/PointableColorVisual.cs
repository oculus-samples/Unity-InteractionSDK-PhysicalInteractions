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
using System.Collections;
using System.Collections.Generic;
using Oculus.Interaction;
using UnityEngine;

namespace Meta.XR.Interaction.Adapters
{
    /// <summary>
    /// Animates a material color between normal, hover and select colors, driven by the pointer
    /// events of an <see cref="IPointable"/>. Pointers are tracked by identifier: the visual is
    /// selected while any pointer is selecting, hovered while any pointer is hovering, and
    /// normal otherwise.
    /// </summary>
    public class PointableColorVisual : MonoBehaviour
    {
        [Serializable]
        public class ColorState
        {
            public Color Color = Color.white;
            public AnimationCurve ColorCurve = AnimationCurve.EaseInOut(0, 0, 1, 1);
            public float ColorTime = 0.1f;
        }

        [SerializeField, Interface(typeof(IPointable))]
        [Tooltip("The pointable whose pointer events drive the color.")]
        private UnityEngine.Object _pointable;
        private IPointable Pointable { get; set; }

        [SerializeField]
        [Tooltip("The material property block the color is written to.")]
        private MaterialPropertyBlockEditor _editor;

        [SerializeField]
        [Tooltip("The shader color property to write.")]
        private string _colorShaderPropertyName = "_Color";

        [SerializeField]
        private ColorState _normalColorState = new ColorState()
        {
            Color = new Color(0.83137256f, 0.83137256f, 0.83137256f),
            ColorTime = 0.05f,
        };
        [SerializeField]
        private ColorState _hoverColorState = new ColorState()
        {
            Color = Color.white,
            ColorTime = 0.05f,
        };
        [SerializeField]
        private ColorState _selectColorState = new ColorState()
        {
            Color = new Color(0.83137256f, 0.83137256f, 0.83137256f),
            ColorTime = 0.02f,
        };

        private readonly HashSet<int> _hoveringPointers = new();
        private readonly HashSet<int> _selectingPointers = new();
        private Color _currentColor;
        private ColorState _target;
        private int _colorShaderID;
        private Coroutine _routine = null;
        private static readonly YieldInstruction _waiter = new WaitForEndOfFrame();

        protected bool _started = false;

        protected virtual void Awake()
        {
            Pointable = _pointable as IPointable;
        }

        protected virtual void Start()
        {
            this.BeginStart(ref _started);

            this.AssertField(Pointable, nameof(_pointable));
            this.AssertField(_editor, nameof(_editor));

            _colorShaderID = Shader.PropertyToID(_colorShaderPropertyName);

            SetColor(_normalColorState.Color);
            UpdateVisual();
            this.EndStart(ref _started);
        }

        protected virtual void OnEnable()
        {
            if (_started)
            {
                UpdateVisual();
                Pointable.WhenPointerEventRaised += HandlePointerEventRaised;
            }
        }

        protected virtual void OnDisable()
        {
            if (_started)
            {
                Pointable.WhenPointerEventRaised -= HandlePointerEventRaised;

                // Pointer events are missed while disabled, so start from normal when re-enabled.
                _hoveringPointers.Clear();
                _selectingPointers.Clear();
                CancelRoutine();
                _target = null;
            }
        }

        private void HandlePointerEventRaised(PointerEvent evt)
        {
            int pointer = evt.Identifier;
            switch (evt.Type)
            {
                case PointerEventType.Hover:
                    _hoveringPointers.Add(pointer);
                    break;
                case PointerEventType.Select:
                    _hoveringPointers.Add(pointer);
                    _selectingPointers.Add(pointer);
                    break;
                case PointerEventType.Unselect:
                    _selectingPointers.Remove(pointer);
                    break;
                case PointerEventType.Unhover:
                case PointerEventType.Cancel:
                    _hoveringPointers.Remove(pointer);
                    _selectingPointers.Remove(pointer);
                    break;
                default:
                    return;
            }
            UpdateVisual();
        }

        protected virtual void UpdateVisual()
        {
            ColorState target = _selectingPointers.Count > 0 ? _selectColorState
                : _hoveringPointers.Count > 0 ? _hoverColorState
                : _normalColorState;
            if (target != _target)
            {
                _target = target;
                CancelRoutine();
                _routine = StartCoroutine(ChangeColor(target));
            }
        }

        private IEnumerator ChangeColor(ColorState targetState)
        {
            Color startColor = _currentColor;
            float timer = 0f;
            do
            {
                timer += Time.deltaTime;
                float normalizedTimer = Mathf.Clamp01(timer / targetState.ColorTime);
                float t = targetState.ColorCurve.Evaluate(normalizedTimer);
                SetColor(Color.Lerp(startColor, targetState.Color, t));

                yield return _waiter;
            }
            while (timer <= targetState.ColorTime);
        }

        private void SetColor(Color color)
        {
            _currentColor = color;
            _editor.MaterialPropertyBlock.SetColor(_colorShaderID, color);
        }

        private void CancelRoutine()
        {
            if (_routine != null)
            {
                StopCoroutine(_routine);
                _routine = null;
            }
        }

        #region Inject

        public void InjectAllPointableColorVisual(IPointable pointable,
            MaterialPropertyBlockEditor editor)
        {
            InjectPointable(pointable);
            InjectMaterialPropertyBlockEditor(editor);
        }

        public void InjectPointable(IPointable pointable)
        {
            _pointable = pointable as UnityEngine.Object;
            Pointable = pointable;
        }

        public void InjectMaterialPropertyBlockEditor(MaterialPropertyBlockEditor editor)
        {
            _editor = editor;
        }

        public void InjectOptionalColorShaderPropertyName(string colorShaderPropertyName)
        {
            _colorShaderPropertyName = colorShaderPropertyName;
        }

        public void InjectOptionalNormalColorState(ColorState normalColorState)
        {
            _normalColorState = normalColorState;
        }

        public void InjectOptionalHoverColorState(ColorState hoverColorState)
        {
            _hoverColorState = hoverColorState;
        }

        public void InjectOptionalSelectColorState(ColorState selectColorState)
        {
            _selectColorState = selectColorState;
        }

        #endregion
    }
}
