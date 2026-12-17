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

namespace Meta.XR.Interaction.Editor
{
    /// <summary>
    /// Draws an <see cref="InteractionFilter"/> flat, without a foldout: the label as a heading with
    /// the mode beside it and, indented beneath, the tag filter or the custom filter field.
    /// Unfiltered shows nothing more.
    /// </summary>
    [CustomPropertyDrawer(typeof(InteractionFilter))]
    internal class InteractionFilterDrawer : PropertyDrawer
    {
        private static float Spacing => EditorGUIUtility.standardVerticalSpacing;
        private static float LineHeight => EditorGUIUtility.singleLineHeight;

        /// <inheritdoc />
        public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
        {
            float height = LineHeight;
            SerializedProperty body = GetBody(property);
            if (body != null)
            {
                height += Spacing + EditorGUI.GetPropertyHeight(body, GUIContent.none, true);
            }
            return height;
        }

        /// <inheritdoc />
        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            label = EditorGUI.BeginProperty(position, label, property);

            SerializedProperty mode = property.FindPropertyRelative("_mode");
            if (string.IsNullOrEmpty(label.tooltip))
            {
                label = new GUIContent(label.text, mode.tooltip);
            }

            Rect row = new Rect(position.x, position.y, position.width, LineHeight);
            Rect modeRect = EditorGUI.PrefixLabel(row, label, EditorStyles.boldLabel);
            int indentLevel = EditorGUI.indentLevel;
            EditorGUI.indentLevel = 0;
            EditorGUI.PropertyField(modeRect, mode, GUIContent.none);
            EditorGUI.indentLevel = indentLevel;

            SerializedProperty body = GetBody(property);
            if (body != null)
            {
                row.y += row.height + Spacing;
                row.height = EditorGUI.GetPropertyHeight(body, GUIContent.none, true);

                EditorGUI.indentLevel++;
                if (body.name == "_customFilter")
                {
                    EditorGUI.PropertyField(row, body);
                }
                else
                {
                    EditorGUI.PropertyField(row, body, GUIContent.none, true);
                }
                EditorGUI.indentLevel--;
            }

            EditorGUI.EndProperty();
        }

        /// <summary>
        /// The property shown beneath the heading for the current mode, or null for Unfiltered.
        /// </summary>
        private static SerializedProperty GetBody(SerializedProperty property)
        {
            switch ((InteractionFilterMode)property.FindPropertyRelative("_mode").enumValueIndex)
            {
                case InteractionFilterMode.Tags:
                    return property.FindPropertyRelative("_tagFilter");
                case InteractionFilterMode.Custom:
                    return property.FindPropertyRelative("_customFilter");
                default:
                    return null;
            }
        }
    }
}
