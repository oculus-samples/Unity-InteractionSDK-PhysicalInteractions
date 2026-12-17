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

using UnityEditor;

namespace Meta.XR.Interaction.Pointing.Editor
{
    /// <summary>
    /// Shows the surface field or the collider list depending on the selected surface type.
    /// </summary>
    [CustomEditor(typeof(SurfaceConfig)), CanEditMultipleObjects]
    internal class SurfaceConfigEditor : UnityEditor.Editor
    {
        private SerializedProperty _script;
        private SerializedProperty _surfaceType;
        private SerializedProperty _surface;
        private SerializedProperty _backingSurface;
        private SerializedProperty _colliders;
        private SerializedProperty _canvas;

        private void OnEnable()
        {
            _script = serializedObject.FindProperty("m_Script");
            _surfaceType = serializedObject.FindProperty("_surfaceType");
            _surface = serializedObject.FindProperty("_surface");
            _backingSurface = serializedObject.FindProperty("_backingSurface");
            _colliders = serializedObject.FindProperty("_colliders");
            _canvas = serializedObject.FindProperty("_canvas");
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.PropertyField(_script);
            }

            EditorGUILayout.PropertyField(_surfaceType);

            bool mixed = _surfaceType.hasMultipleDifferentValues;
            var surfaceType = (SurfaceConfig.SurfaceType)_surfaceType.enumValueIndex;
            if (mixed || surfaceType == SurfaceConfig.SurfaceType.Surface)
            {
                EditorGUILayout.PropertyField(_surface);
            }
            if (mixed || surfaceType == SurfaceConfig.SurfaceType.Colliders)
            {
                EditorGUILayout.PropertyField(_colliders, true);
            }

            EditorGUILayout.PropertyField(_backingSurface);
            EditorGUILayout.PropertyField(_canvas);

            serializedObject.ApplyModifiedProperties();
        }
    }
}
