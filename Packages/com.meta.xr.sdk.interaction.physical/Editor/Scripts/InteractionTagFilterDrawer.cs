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
    /// Draws an <see cref="InteractionTagFilter"/> flat, without a foldout: "Required Tags" and
    /// "Excluded Tags" rows, each with an Any/All popup before its tags. A non-empty label is drawn as
    /// a heading with the rows indented beneath it.
    /// </summary>
    [CustomPropertyDrawer(typeof(InteractionTagFilter))]
    internal class InteractionTagFilterDrawer : PropertyDrawer
    {
        private const float MatchWidth = 50f;
        private const float MatchGap = 2f;

        private static float Spacing => EditorGUIUtility.standardVerticalSpacing;
        private static float LineHeight => EditorGUIUtility.singleLineHeight;

        /// <inheritdoc />
        public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
        {
            float rows = LineHeight + Spacing + LineHeight;
            return HasHeading(label) ? LineHeight + Spacing + rows : rows;
        }

        /// <inheritdoc />
        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            label = EditorGUI.BeginProperty(position, label, property);

            Rect row = new Rect(position.x, position.y, position.width, LineHeight);
            bool hasHeading = HasHeading(label);
            if (hasHeading)
            {
                EditorGUI.LabelField(row, label, EditorStyles.boldLabel);
                row.y += LineHeight + Spacing;
                EditorGUI.indentLevel++;
            }

            DrawTagsRow(row, property.FindPropertyRelative("_requiredTags"),
                property.FindPropertyRelative("_requiredMatch"));

            row.y += LineHeight + Spacing;
            DrawTagsRow(row, property.FindPropertyRelative("_excludedTags"),
                property.FindPropertyRelative("_excludedMatch"));

            if (hasHeading)
            {
                EditorGUI.indentLevel--;
            }

            EditorGUI.EndProperty();
        }

        /// <summary>
        /// Draws a labeled row: the Any/All popup, then the tag dropdown.
        /// </summary>
        private static void DrawTagsRow(Rect row, SerializedProperty tags, SerializedProperty match)
        {
            Rect field = EditorGUI.PrefixLabel(row, new GUIContent(tags.displayName, tags.tooltip));
            Rect matchRect = new Rect(field.x, field.y, MatchWidth, LineHeight);
            Rect tagsRect = new Rect(matchRect.xMax + MatchGap, field.y,
                field.width - MatchWidth - MatchGap, LineHeight);

            DrawUnindented(tagsRect, tags);
            DrawUnindented(matchRect, match);
            GUI.Label(matchRect, new GUIContent(string.Empty, match.tooltip));
        }

        private static bool HasHeading(GUIContent label) =>
            label != null && label != GUIContent.none && !string.IsNullOrEmpty(label.text);

        /// <summary>
        /// Draws a property in a rect that is already past its prefix label, so the indent level is
        /// not applied a second time.
        /// </summary>
        private static void DrawUnindented(Rect rect, SerializedProperty property)
        {
            int indentLevel = EditorGUI.indentLevel;
            EditorGUI.indentLevel = 0;
            EditorGUI.PropertyField(rect, property, GUIContent.none);
            EditorGUI.indentLevel = indentLevel;
        }
    }
}
