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

using Meta.XR.Interaction.Adapters;
using UnityEditor;
using UnityEngine;

namespace Meta.XR.Interaction.Editor
{
    /// <summary>
    /// Draws the element and its <see cref="InteractionFilter"/> flat, without a foldout.
    /// </summary>
    [CustomPropertyDrawer(typeof(InteractableElement))]
    [CustomPropertyDrawer(typeof(PointableElementEntry))]
    internal class InteractableElementDrawer : PropertyDrawer
    {
        private static float Spacing => EditorGUIUtility.standardVerticalSpacing;

        /// <inheritdoc />
        public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
        {
            return EditorGUI.GetPropertyHeight(property.FindPropertyRelative("_element"))
                + Spacing + EditorGUI.GetPropertyHeight(property.FindPropertyRelative("_filter"), true);
        }

        /// <inheritdoc />
        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            EditorGUI.BeginProperty(position, label, property);

            SerializedProperty element = property.FindPropertyRelative("_element");
            SerializedProperty filter = property.FindPropertyRelative("_filter");

            Rect row = position;
            row.height = EditorGUI.GetPropertyHeight(filter, true);
            EditorGUI.PropertyField(row, filter, new GUIContent("Filters", filter.tooltip), true);

            row.y += row.height + Spacing;
            row.height = EditorGUI.GetPropertyHeight(element);
            EditorGUI.PropertyField(row, element);

            EditorGUI.EndProperty();
        }
    }
}
