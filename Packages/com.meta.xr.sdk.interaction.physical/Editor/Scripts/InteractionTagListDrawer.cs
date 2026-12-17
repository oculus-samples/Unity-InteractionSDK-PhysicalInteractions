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
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Meta.XR.Interaction.Editor
{
    /// <summary>
    /// Draws an <see cref="InteractionTagList"/> as a multi-select dropdown of the
    /// <see cref="InteractionTag"/> assets in the project.
    /// </summary>
    [CustomPropertyDrawer(typeof(InteractionTagList))]
    internal class InteractionTagListDrawer : PropertyDrawer
    {
        private const int MaxSummarizedTags = 3;

        /// <inheritdoc />
        public override float GetPropertyHeight(SerializedProperty property, GUIContent label) =>
            EditorGUIUtility.singleLineHeight;

        /// <inheritdoc />
        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            label = EditorGUI.BeginProperty(position, label, property);

            SerializedProperty tags = property.FindPropertyRelative("_tags");
            Rect fieldRect = EditorGUI.PrefixLabel(position, label);

            if (tags == null || property.hasMultipleDifferentValues)
            {
                EditorGUI.LabelField(fieldRect, "—");
            }
            else if (EditorGUI.DropdownButton(
                fieldRect, new GUIContent(Summarize(tags), label.tooltip), FocusType.Keyboard))
            {
                PopupWindow.Show(fieldRect, new TagPicker(tags, fieldRect.width));
            }

            EditorGUI.EndProperty();
        }

        private static string Summarize(SerializedProperty tags)
        {
            if (tags.arraySize == 0)
            {
                return "None";
            }

            var builder = new StringBuilder();
            int unassigned = 0;

            for (int i = 0; i < tags.arraySize && i < MaxSummarizedTags; i++)
            {
                UnityEngine.Object tag = tags.GetArrayElementAtIndex(i).objectReferenceValue;
                if (tag == null)
                {
                    unassigned++;
                    continue;
                }

                if (builder.Length > 0)
                {
                    builder.Append(", ");
                }

                builder.Append(DisplayName(tag));
            }

            if (tags.arraySize > MaxSummarizedTags)
            {
                builder.Append($" (+{tags.arraySize - MaxSummarizedTags})");
            }

            if (unassigned > 0)
            {
                builder.Append(builder.Length > 0 ? ", " : string.Empty);
                builder.Append($"{unassigned} unassigned");
            }

            return builder.ToString();
        }

        /// <summary>
        /// A dropdown section: an <see cref="InteractionTagGroup"/>'s tags, or the ungrouped tags.
        /// </summary>
        private readonly struct Category
        {
            internal readonly string Name;
            internal readonly List<InteractionTag> Tags;

            internal Category(string name, List<InteractionTag> tags)
            {
                Name = name;
                Tags = tags;
            }
        }

        private const string UngroupedCategoryName = "Other";

        private static string DisplayName(UnityEngine.Object asset) =>
            ObjectNames.NicifyVariableName(asset.name);

        /// <summary>
        /// Builds the dropdown sections: groups inside packages, then groups in the project, each
        /// ordered by <see cref="InteractionTagGroup.DisplayOrder"/> and then name, with ungrouped tags
        /// last under "Other". A tag in several groups is listed in each of them.
        /// </summary>
        private static List<Category> LoadCategories()
        {
            var categories = new List<Category>();
            var groupedTags = new HashSet<InteractionTag>();

            var groups = AssetDatabase.FindAssets($"t:{nameof(InteractionTagGroup)}")
                .Select(AssetDatabase.GUIDToAssetPath)
                .Select(path => (path, group: AssetDatabase.LoadAssetAtPath<InteractionTagGroup>(path)))
                .Where(entry => entry.group != null)
                .OrderBy(entry => entry.path.StartsWith("Packages/", StringComparison.Ordinal) ? 0 : 1)
                .ThenBy(entry => entry.group.DisplayOrder)
                .ThenBy(entry => entry.group.name, StringComparer.OrdinalIgnoreCase);

            foreach ((string _, InteractionTagGroup group) in groups)
            {
                var tags = new List<InteractionTag>();
                foreach (InteractionTag tag in group.Tags)
                {
                    if (tag != null && !tags.Contains(tag))
                    {
                        tags.Add(tag);
                        groupedTags.Add(tag);
                    }
                }

                if (tags.Count > 0)
                {
                    categories.Add(new Category(DisplayName(group), tags));
                }
            }

            List<InteractionTag> ungrouped = AssetDatabase.FindAssets($"t:{nameof(InteractionTag)}")
                .Select(AssetDatabase.GUIDToAssetPath)
                .Select(AssetDatabase.LoadAssetAtPath<InteractionTag>)
                .Where(tag => tag != null && !groupedTags.Contains(tag))
                .OrderBy(tag => tag.name, StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (ungrouped.Count > 0)
            {
                categories.Add(new Category(UngroupedCategoryName, ungrouped));
            }

            return categories;
        }

        /// <summary>
        /// The multi-select popup. A <see cref="GenericMenu"/> would close after each click, making
        /// several tags tedious to assign.
        /// </summary>
        private class TagPicker : PopupWindowContent
        {
            private const float MinWidth = 240f;
            private const float MaxHeight = 300f;
            private const float RowHeight = 18f;

            private readonly SerializedProperty _tags;
            private readonly float _width;
            private readonly List<Category> _categories;

            private string _search = string.Empty;
            private Vector2 _scroll;

            internal TagPicker(SerializedProperty tags, float width)
            {
                _tags = tags;
                _width = width;
                _categories = LoadCategories();
            }

            /// <inheritdoc />
            public override Vector2 GetWindowSize()
            {
                int rows = _categories.Sum(category => category.Tags.Count + 1);
                float height = Mathf.Min(MaxHeight, 46f + rows * RowHeight);
                return new Vector2(Mathf.Max(MinWidth, _width), height);
            }

            /// <inheritdoc />
            public override void OnGUI(Rect rect)
            {
                // The inspector can rebuild while this popup is open, disposing the SerializedObject.
                if (!IsUsable())
                {
                    editorWindow.Close();
                    return;
                }

                _tags.serializedObject.Update();

                GUILayout.BeginArea(new Rect(rect.x + 4, rect.y + 4, rect.width - 8, rect.height - 8));

                _search = EditorGUILayout.TextField(_search, EditorStyles.toolbarSearchField);

                if (_categories.Count == 0)
                {
                    EditorGUILayout.HelpBox(
                        "No Interaction Tags found. Create one with Assets → Create → Meta " +
                        "→ XR → Interaction → Interaction Tag.",
                        MessageType.Info);
                }
                else
                {
                    DrawRows();
                }

                GUILayout.EndArea();
            }

            private void DrawRows()
            {
                _scroll = EditorGUILayout.BeginScrollView(_scroll);

                foreach (Category category in _categories)
                {
                    if (!category.Tags.Any(MatchesSearch))
                    {
                        continue;
                    }

                    EditorGUILayout.LabelField(category.Name, EditorStyles.boldLabel);

                    foreach (InteractionTag tag in category.Tags)
                    {
                        if (MatchesSearch(tag))
                        {
                            DrawRow(tag);
                        }
                    }
                }

                EditorGUILayout.EndScrollView();
            }

            private bool MatchesSearch(InteractionTag tag) =>
                tag != null &&
                (string.IsNullOrEmpty(_search) ||
                    tag.name.IndexOf(_search, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    DisplayName(tag).IndexOf(_search, StringComparison.OrdinalIgnoreCase) >= 0);

            private void DrawRow(InteractionTag tag)
            {
                int index = IndexOf(tag);
                bool selected = EditorGUILayout.ToggleLeft(DisplayName(tag), index >= 0);

                if (selected && index < 0)
                {
                    _tags.arraySize++;
                    _tags.GetArrayElementAtIndex(_tags.arraySize - 1).objectReferenceValue = tag;
                    _tags.serializedObject.ApplyModifiedProperties();
                }
                else if (!selected && index >= 0)
                {
                    // On an object reference array, deleting an element only clears it unless the
                    // reference is cleared first.
                    _tags.GetArrayElementAtIndex(index).objectReferenceValue = null;
                    _tags.DeleteArrayElementAtIndex(index);
                    _tags.serializedObject.ApplyModifiedProperties();
                }
            }

            private int IndexOf(InteractionTag tag)
            {
                for (int i = 0; i < _tags.arraySize; i++)
                {
                    if (_tags.GetArrayElementAtIndex(i).objectReferenceValue == tag)
                    {
                        return i;
                    }
                }

                return -1;
            }

            private bool IsUsable()
            {
                try
                {
                    return _tags != null && _tags.serializedObject != null && _tags.arraySize >= 0;
                }
                catch (Exception)
                {
                    return false;
                }
            }
        }
    }
}
