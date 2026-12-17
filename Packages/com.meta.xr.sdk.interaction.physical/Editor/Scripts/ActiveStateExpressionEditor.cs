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
using UnityEditorInternal;
using UnityEngine;
using Oculus.Interaction.Editor;

namespace Meta.XR.Interaction.Editor
{
    /// <summary>
    /// Draws a single <see cref="ActiveStateExpression.ExpressionToken"/> as one compact row: an enum
    /// popup for the token type, plus an object slot (reusing the SDK <c>InterfaceDrawer</c>) that is
    /// only shown when the token is an operand.
    /// </summary>
    [CustomPropertyDrawer(typeof(ActiveStateExpression.ExpressionToken))]
    public class ExpressionTokenDrawer : PropertyDrawer
    {
        private const float Spacing = 4f;
        private const float TypeWidth = 90f;
        private const float FlagsWidth = 160f;

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            EditorGUI.BeginProperty(position, label, property);

            SerializedProperty typeProp = property.FindPropertyRelative("_type");
            SerializedProperty activeStateProp = property.FindPropertyRelative("_activeState");
            SerializedProperty interactorProp = property.FindPropertyRelative("_interactor");
            SerializedProperty handProp = property.FindPropertyRelative("_hand");
            SerializedProperty interactorPropertyProp =
                property.FindPropertyRelative("_interactorProperty");

            Rect typeRect = new Rect(position.x, position.y, TypeWidth, EditorGUIUtility.singleLineHeight);
            EditorGUI.PropertyField(typeRect, typeProp, GUIContent.none);

            var type = (ActiveStateExpression.TokenType)typeProp.intValue;
            bool isActiveState = type == ActiveStateExpression.TokenType.ActiveState;
            bool isInteractor = type == ActiveStateExpression.TokenType.Interactor;
            bool isHand = type == ActiveStateExpression.TokenType.Hand;
            SerializedProperty operandProp = isHand ? handProp : activeStateProp;

            if (isActiveState || isHand)
            {
                Rect rightRect = new Rect(
                    typeRect.xMax + Spacing,
                    position.y,
                    position.xMax - typeRect.xMax - Spacing,
                    EditorGUIUtility.singleLineHeight);
                // Reuses the SDK InterfaceDrawer via the [Interface] attribute on the field.
                EditorGUI.PropertyField(rightRect, operandProp, GUIContent.none);
            }
            else if (isInteractor)
            {
                Rect flagsRect = new Rect(
                    position.xMax - FlagsWidth,
                    position.y,
                    FlagsWidth,
                    EditorGUIUtility.singleLineHeight);
                Rect objectRect = new Rect(
                    typeRect.xMax + Spacing,
                    position.y,
                    flagsRect.xMin - typeRect.xMax - 2 * Spacing,
                    EditorGUIUtility.singleLineHeight);
                // Reuses the SDK InterfaceDrawer via the [Interface] attribute on the field.
                EditorGUI.PropertyField(objectRect, interactorProp, GUIContent.none);
                EditorGUI.PropertyField(flagsRect, interactorPropertyProp, GUIContent.none);
            }

            EditorGUI.EndProperty();
        }

        public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
        {
            return EditorGUIUtility.singleLineHeight;
        }
    }

    /// <summary>
    /// Custom inspector for <see cref="ActiveStateExpression"/>. Draws the standard SDK inspector, then
    /// a warning when the token sequence is malformed.
    /// </summary>
    [CustomEditor(typeof(ActiveStateExpression))]
    [CanEditMultipleObjects]
    public class ActiveStateExpressionEditor : SimplifiedEditor
    {
        private ReorderableList _tokensList;

        protected override void OnEnable()
        {
            base.OnEnable();

            _tokensList = new ReorderableList(serializedObject, serializedObject.FindProperty("_tokens"),
                draggable: true, displayHeader: true, displayAddButton: true, displayRemoveButton: true);
            _tokensList.drawHeaderCallback = rect => EditorGUI.LabelField(rect, "Tokens");
            _tokensList.elementHeight = EditorGUIUtility.singleLineHeight + 4f;
            _tokensList.drawElementCallback = (rect, index, isActive, isFocused) =>
            {
                rect.y += 2f;
                rect.height = EditorGUIUtility.singleLineHeight;
                EditorGUI.PropertyField(rect, _tokensList.serializedProperty.GetArrayElementAtIndex(index),
                    GUIContent.none);
            };
            _tokensList.onAddCallback = AddToken;
            _editorDrawer.Draw("_tokens", property => _tokensList.DoLayoutList());
        }

        private static void AddToken(ReorderableList list)
        {
            SerializedProperty tokens = list.serializedProperty;
            int index = tokens.arraySize;
            tokens.arraySize++;
            SerializedProperty token = tokens.GetArrayElementAtIndex(index);
            token.FindPropertyRelative("_type").intValue = (int)ActiveStateExpression.TokenType.ActiveState;
            token.FindPropertyRelative("_activeState").objectReferenceValue = null;
            token.FindPropertyRelative("_interactor").objectReferenceValue = null;
            token.FindPropertyRelative("_hand").objectReferenceValue = null;
            token.FindPropertyRelative("_interactorProperty").intValue = 0;
            list.index = index;
        }

        public override void OnInspectorGUI()
        {
            base.OnInspectorGUI();

            if (targets.Length != 1)
            {
                return;
            }

            var expression = target as ActiveStateExpression;
            if (expression == null)
            {
                return;
            }

            EditorGUILayout.Space();

            if (!expression.TryValidate(out string error))
            {
                EditorGUILayout.HelpBox(
                    $"The expression is malformed: {error}", MessageType.Warning);
            }
        }
    }
}
