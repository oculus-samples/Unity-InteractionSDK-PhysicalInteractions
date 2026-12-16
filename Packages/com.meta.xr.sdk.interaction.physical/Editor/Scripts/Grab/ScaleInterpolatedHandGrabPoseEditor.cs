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

using System.Linq;
using Meta.XR.Interaction.Input;
using Oculus.Interaction.Editor;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;
using Handedness = Oculus.Interaction.Input.Handedness;
using EditorWorldSpace = Meta.XR.Interaction.Editor.EditorWorldSpace;

namespace Meta.XR.Interaction.Grab.Editor
{
    /// <summary>Authors scale keys and previews editor-only interpolation and extrapolation.</summary>
    [CustomEditor(typeof(ScaleInterpolatedHandGrabPose))]
    public class ScaleInterpolatedHandGrabPoseEditor : UnityEditor.Editor
    {
        private ScaleInterpolatedHandGrabPose _family;
        private ReorderableList _keys;
        private float _requestedScale = 1f;
        private Handedness _handedness;
        private HandGrabPoseGhost _ghost;
        private Transform _ghostTrackingSpace;
        private Handedness _ghostHandedness;
        private ScaleInterpolatedHandGrabPoseAuthoring.PoseData _poseData;
        private string _previewError;
        private double _nextPreviewUpdate;

        private void OnEnable()
        {
            _family = (ScaleInterpolatedHandGrabPose)target;
            SyncTrackingSpace();
            _keys = new ReorderableList(serializedObject, serializedObject.FindProperty("_handGrabPoses"),
                true, true, false, true);
            _keys.drawHeaderCallback = rect => EditorGUI.LabelField(rect, "HandGrabPoses");
            _keys.drawElementCallback = DrawKey;
            _keys.onRemoveCallback = list =>
            {
                // Flush inspector ref edits before removing a key.
                ApplyInspectorChanges();
                ScaleInterpolatedHandGrabPoseAuthoring.RemoveKey(_family, list.index);
                serializedObject.Update();
                RefreshPreview();
            };
            HandGrabPose first = FirstHandGrabPose;
            if (first != null && first.HandData != null)
            {
                _handedness = first.HandData.Handedness;
            }
            Undo.undoRedoPerformed += HandleUndoRedo;
            AssemblyReloadEvents.beforeAssemblyReload += DestroyPreview;
            EditorApplication.playModeStateChanged += HandlePlayModeChanged;
            EditorApplication.update += UpdatePreview;
        }

        private void OnDisable()
        {
            Undo.undoRedoPerformed -= HandleUndoRedo;
            AssemblyReloadEvents.beforeAssemblyReload -= DestroyPreview;
            EditorApplication.playModeStateChanged -= HandlePlayModeChanged;
            EditorApplication.update -= UpdatePreview;
            DestroyPreview();
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            bool editMode = !EditorApplication.isPlayingOrWillChangePlaymode;
            if (editMode)
            {
                RefreshPreview();
            }
            else
            {
                _poseData = ScaleInterpolatedHandGrabPoseAuthoring.GatherPoseData(_family, _handedness, false);
            }
            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.PropertyField(serializedObject.FindProperty("m_Script"));
            }
            using (new EditorGUI.DisabledScope(!editMode))
            {
                EditorGUILayout.PropertyField(serializedObject.FindProperty("_trackingSpace"));
                _keys.DoLayoutList();
                ApplyInspectorChanges();
                if (GUILayout.Button("Refresh Children"))
                {
                    ApplyInspectorChanges();
                    ScaleInterpolatedHandGrabPoseAuthoring.RefreshChildren(_family);
                    serializedObject.Update();
                }
                DrawScaleAuthoring(editMode);
            }
            if (!editMode)
            {
                EditorGUILayout.HelpBox("Scale preview, extrapolation and key authoring are Edit Mode only. "
                    + "Runtime evaluation continues to clamp to the HandGrabPoses scale range.", MessageType.Info);
            }
            DrawDiagnostics();
        }

        private void ApplyInspectorChanges()
        {
            if (serializedObject.ApplyModifiedProperties())
            {
                RefreshPreview();
                Repaint();
            }
        }

        private void DrawScaleAuthoring(bool editMode)
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Scale Authoring (Editor Only)", EditorStyles.boldLabel);
            EditorGUI.BeginChangeCheck();
            _handedness = (Handedness)EditorGUILayout.EnumPopup("Preview Hand", _handedness);
            GetSliderBounds(out float minimum, out float maximum);
            _requestedScale = EditorGUILayout.Slider("Scrub Scale", _requestedScale, minimum, maximum);
            if (EditorGUI.EndChangeCheck())
            {
                RefreshPreview();
                SceneView.RepaintAll();
            }
            bool valid = _poseData.TrackingSpace != null && _poseData.Keys.Count > 0;
            DrawRuler(minimum, maximum, valid);
            EditorGUILayout.LabelField("Green: interpolation; red: extrapolation (Editor only).",
                EditorStyles.wordWrappedMiniLabel);
            if (editMode && HasHandGrabPoses && !string.IsNullOrEmpty(_previewError))
            {
                EditorGUILayout.HelpBox(_previewError, MessageType.Warning);
            }
            bool canBake = editMode && valid && string.IsNullOrEmpty(_previewError);
            bool canCreate = ScaleInterpolatedHandGrabPoseAuthoring.CanCreate(_family);
            using (new EditorGUI.DisabledScope(!canCreate || (HasHandGrabPoses && !canBake)))
            {
                if (GUILayout.Button($"Add Key at {_requestedScale:0.###} scale"))
                {
                    HandGrabPose key = HasHandGrabPoses
                        ? ScaleInterpolatedHandGrabPoseAuthoring.CreatePreviewKey(_family, _requestedScale, _handedness)
                        : ScaleInterpolatedHandGrabPoseAuthoring.CreateDefaultKey(_family, _requestedScale, _handedness, true);
                    SelectCreatedKey(key);
                }
            }
        }

        private void SelectCreatedKey(HandGrabPose key)
        {
            serializedObject.Update();
            _keys.index = _family.Poses.Count - 1;
            EditorGUIUtility.PingObject(key);
            RefreshPreview();
        }

        private void GetSliderBounds(out float minimum, out float maximum)
        {
            minimum = Mathf.Min(0.5f, _poseData.Scales.Values.DefaultIfEmpty(0.5f).Min());
            maximum = Mathf.Max(1.5f, _poseData.Scales.Values.DefaultIfEmpty(1.5f).Max());
        }

        private void DrawRuler(float minimum, float maximum, bool valid)
        {
            Rect rect = GUILayoutUtility.GetRect(40f, 44f, GUILayout.ExpandWidth(true));
            rect.xMin += 12f;
            rect.xMax -= 12f;
            float y = rect.y + 12f;
            EditorGUI.DrawRect(new Rect(rect.x, y, rect.width, 1f), Color.gray);
            float ScaleX(float scale) => Mathf.Lerp(rect.x, rect.xMax,
                Mathf.InverseLerp(minimum, maximum, scale));
            if (valid)
            {
                float lower = ScaleX(_poseData.Scales[_poseData.Keys[0]]);
                float upper = ScaleX(_poseData.Scales[_poseData.Keys[_poseData.Keys.Count - 1]]);
                if (_poseData.Keys.Count > 1)
                {
                    Color extrapolationColor = new Color(0.85f, 0.2f, 0.2f, 0.6f);
                    EditorGUI.DrawRect(new Rect(rect.x, y - 2f, lower - rect.x, 5f), extrapolationColor);
                    EditorGUI.DrawRect(new Rect(upper, y - 2f, rect.xMax - upper, 5f), extrapolationColor);
                }
                EditorGUI.DrawRect(new Rect(lower, y - 2f, Mathf.Max(2f, upper - lower), 5f),
                    new Color(0.2f, 0.65f, 0.35f, 0.6f));
            }
            foreach (var poseScale in _poseData.Scales)
            {
                Rect marker = new Rect(ScaleX(poseScale.Value) - 5f, y - 7f, 10f, 15f);
                EditorGUI.DrawRect(marker, Color.gray);
                GUI.Label(marker, new GUIContent("", $"{poseScale.Key.name}: {poseScale.Value:0.###}"));
            }
            EditorGUI.DrawRect(new Rect(ScaleX(_requestedScale) - 1f, y - 10f, 2f, 22f),
                new Color(0.95f, 0.65f, 0.15f));
            GUI.Label(new Rect(rect.x, y + 13f, 60f, 18f), minimum.ToString("0.###"), EditorStyles.miniLabel);
            GUI.Label(new Rect(rect.xMax - 60f, y + 13f, 60f, 18f), maximum.ToString("0.###"),
                new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.UpperRight });
        }

        internal void OnSceneGUI()
        {
            RefreshPreview();
        }

        private void UpdatePreview()
        {
            if (EditorApplication.timeSinceStartup < _nextPreviewUpdate)
            {
                return;
            }
            _nextPreviewUpdate = EditorApplication.timeSinceStartup + 0.1;
            // Also catches transform, surface and external-hand changes in other inspectors.
            if (HasHandGrabPoses && !EditorApplication.isPlayingOrWillChangePlaymode)
            {
                string previousError = _previewError;
                RefreshPreview();
                if (_ghost != null || previousError != _previewError)
                {
                    Repaint();
                    SceneView.RepaintAll();
                }
            }
        }

        private void SyncTrackingSpace()
        {
            if (_family == null || _family.TrackingSpace != null || _family.transform.parent == null
                || EditorApplication.isPlayingOrWillChangePlaymode || EditorUtility.IsPersistent(_family))
            {
                return;
            }

            // Match the individual pose editor's parent tracking space for Prefab Mode offsets.
            _family.InjectTrackingSpace(_family.transform.parent);
            PrefabUtility.RecordPrefabInstancePropertyModifications(_family);
            EditorUtility.SetDirty(_family);
            serializedObject.Update();
        }

        private void RefreshPreview()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                DestroyPreview();
                return;
            }
            SyncTrackingSpace();
            _poseData = ScaleInterpolatedHandGrabPoseAuthoring.GatherPoseData(_family, _handedness);
            if (EditorUtility.IsPersistent(_family))
            {
                DestroyPreview();
                ScaleInterpolatedHandGrabPoseAuthoring.TryEvaluate(_poseData, _requestedScale, true,
                    new HandData(_handedness), out _, out _previewError);
                return;
            }
            Transform trackingSpace = EditorWorldSpace.Resolve(_family.TrackingSpace);
            // Keep ghosts in a live scene even when their tracking space is a prefab asset.
            Transform ghostParent = _family.TrackingSpace != null && !EditorUtility.IsPersistent(trackingSpace)
                ? trackingSpace : _family.transform;
            if (_ghost == null || _ghostTrackingSpace != trackingSpace || _ghostHandedness != _handedness)
            {
                DestroyPreview();
                _ghostTrackingSpace = trackingSpace;
                _ghostHandedness = _handedness;
                _ghost = new HandGrabPoseGhost(_handedness, ghostParent);
            }
            float ghostScale = _requestedScale * Mathf.Abs(trackingSpace.lossyScale.x)
                / Mathf.Abs(ghostParent.lossyScale.x);
            if (!ScaleInterpolatedHandGrabPoseAuthoring.TryEvaluate(_poseData, _requestedScale, true,
                _ghost.HandData, out _, out string error))
            {
                DestroyPreview();
                _previewError = error;
                return;
            }
            _previewError = null;
            _ghost.Refresh(trackingSpace, ghostScale);
            EditorApplication.QueuePlayerLoopUpdate();
        }

        private void DestroyPreview()
        {
            _ghost?.Dispose();
            _ghost = null;
            _ghostTrackingSpace = null;
            _previewError = null;
        }

        private void HandlePlayModeChanged(PlayModeStateChange state)
        {
            DestroyPreview();
            Repaint();
        }

        private void DrawKey(Rect rect, int index, bool active, bool focused)
        {
            rect.y += 2f;
            rect.height = EditorGUIUtility.singleLineHeight;
            SerializedProperty entry = _keys.serializedProperty.GetArrayElementAtIndex(index);
            Rect referenceRect = new Rect(rect.x, rect.y, Mathf.Max(20f, rect.width - 94f), rect.height);
            EditorGUI.PropertyField(referenceRect, entry, GUIContent.none);
            Rect statusRect = new Rect(referenceRect.xMax + 4f, rect.y, 90f, rect.height);
            HandGrabPose pose = (HandGrabPose)entry.objectReferenceValue;
            if (pose == null)
            {
                EditorGUI.LabelField(statusRect, "No pose");
            }
            else if (_poseData.Scales.TryGetValue(pose, out float scale))
            {
                EditorGUI.BeginChangeCheck();
                float requested = EditorGUI.DelayedFloatField(statusRect, scale);
                if (EditorGUI.EndChangeCheck())
                {
                    ApplyInspectorChanges();
                    ScaleInterpolatedHandGrabPoseAuthoring.SetKeyScale(_family, pose, requested);
                    RefreshPreview();
                }
            }
            else
            {
                EditorGUI.LabelField(statusRect, "No scale");
            }
        }

        private void DrawDiagnostics()
        {
            foreach (string diagnostic in _poseData.Diagnostics)
            {
                EditorGUILayout.HelpBox(diagnostic, MessageType.Warning);
            }
        }

        private HandGrabPose FirstHandGrabPose => _family.Poses.FirstOrDefault(pose => pose != null);

        private bool HasHandGrabPoses => FirstHandGrabPose != null;

        private void HandleUndoRedo()
        {
            serializedObject.Update();
            DestroyPreview();
            RefreshPreview();
            Repaint();
            SceneView.RepaintAll();
        }

    }
}
