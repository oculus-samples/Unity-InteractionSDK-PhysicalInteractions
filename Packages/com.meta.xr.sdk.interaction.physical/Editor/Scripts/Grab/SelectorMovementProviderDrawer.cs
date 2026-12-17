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
using UnityEngine;

namespace Meta.XR.Interaction.Grab.Editor
{
    /// <summary>Draws movement provider selection inline, without a foldout or additional indentation.</summary>
    [CustomPropertyDrawer(typeof(SelectorMovementProvider))]
    public class SelectorMovementProviderDrawer : PropertyDrawer
    {
        public override float GetPropertyHeight(SerializedProperty property, GUIContent label) =>
            EditorGUI.GetPropertyHeight(property.FindPropertyRelative("_movementType"), true)
            + EditorGUIUtility.standardVerticalSpacing
            + EditorGUI.GetPropertyHeight(property.FindPropertyRelative("_customMovementProvider"), true);

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            EditorGUI.BeginProperty(position, label, property);
            SerializedProperty type = property.FindPropertyRelative("_movementType");
            SerializedProperty provider = property.FindPropertyRelative("_customMovementProvider");

            position.height = EditorGUI.GetPropertyHeight(type, true);
            EditorGUI.PropertyField(position, type, true);
            position.y += position.height + EditorGUIUtility.standardVerticalSpacing;
            position.height = EditorGUI.GetPropertyHeight(provider, true);
            EditorGUI.PropertyField(position, provider, true);
            EditorGUI.EndProperty();
        }
    }
}
