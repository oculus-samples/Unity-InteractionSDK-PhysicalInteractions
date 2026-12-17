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
using Oculus.Interaction.Editor;
using Oculus.Interaction.Hands.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using HandJointId = Oculus.Interaction.Input.HandJointId;

namespace Meta.XR.Interaction.Input.Editor
{
    /// <summary>
    /// Inspector for <see cref="HandJointTransforms"/>, drawing one labeled bone slot per joint
    /// and offering a button that maps the whole skeleton from bone names.
    /// </summary>
    [CustomEditor(typeof(HandJointTransforms))]
    public class HandJointTransformsEditor : SimplifiedEditor
    {
        private const string JointsField = "_jointTransforms";
        private const string JointIdField = nameof(JointToTransformReference.jointId);
        private const string TransformField = nameof(JointToTransformReference.jointTransform);

        /// <summary>
        /// Scratch target for <see cref="HandJointsAutoPopulatorHelper"/>, which writes into a flat
        /// Transform array indexed by <see cref="HandJointId"/>. <see cref="HandJointTransforms"/>
        /// stores {jointId, transform} pairs instead, so the mapped result is copied across rather
        /// than written in place. Reusing the helper keeps this in step with the legacy hand visual
        /// rather than duplicating its bone-name matching.
        /// </summary>
        private class JointScratch : ScriptableObject
        {
            public Transform[] Joints;
        }

        private SerializedProperty _jointTransforms;

        protected override void OnEnable()
        {
            base.OnEnable();
            _jointTransforms = serializedObject.FindProperty(JointsField);
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            DrawPropertiesExcluding(serializedObject, JointsField);

            if (GUILayout.Button("Auto Map Joints"))
            {
                AutoMapJoints();
            }

            EditorGUILayout.Space();
            DrawJoints();

            serializedObject.ApplyModifiedProperties();
        }

        private void DrawJoints()
        {
            NormalizeJointList();

            EditorGUILayout.LabelField("Joints", EditorStyles.boldLabel);
            for (int i = 0; i < _jointTransforms.arraySize; i++)
            {
                SerializedProperty element = _jointTransforms.GetArrayElementAtIndex(i);
                SerializedProperty transform = element.FindPropertyRelative(TransformField);
                HandJointId jointId =
                    (HandJointId)element.FindPropertyRelative(JointIdField).intValue;

                transform.objectReferenceValue = EditorGUILayout.ObjectField(
                    jointId.ToString(), transform.objectReferenceValue, typeof(Transform), true);
            }
        }

        /// <summary>
        /// Forces the list to exactly one entry per joint, in <see cref="HandJointId"/> order,
        /// preserving anything already assigned. Without this the labeled rows below could drift
        /// out of step with the joints they claim to be, if the list were edited by hand.
        /// </summary>
        private void NormalizeJointList()
        {
            int count = (int)HandJointId.HandEnd - (int)HandJointId.HandStart;
            if (IsNormalized(count))
            {
                return;
            }

            Dictionary<int, UnityEngine.Object> assigned = new Dictionary<int, UnityEngine.Object>();
            for (int i = 0; i < _jointTransforms.arraySize; i++)
            {
                SerializedProperty element = _jointTransforms.GetArrayElementAtIndex(i);
                int jointId = element.FindPropertyRelative(JointIdField).intValue;
                if (!assigned.ContainsKey(jointId))
                {
                    assigned[jointId] = element.FindPropertyRelative(TransformField).objectReferenceValue;
                }
            }

            _jointTransforms.arraySize = count;
            for (int i = 0; i < count; i++)
            {
                SerializedProperty element = _jointTransforms.GetArrayElementAtIndex(i);
                // intValue rather than enumValueIndex: HandJointId has a negative Invalid member,
                // so declaration index and underlying value do not match.
                element.FindPropertyRelative(JointIdField).intValue = i;
                assigned.TryGetValue(i, out UnityEngine.Object transform);
                element.FindPropertyRelative(TransformField).objectReferenceValue = transform;
            }
        }

        private bool IsNormalized(int count)
        {
            if (_jointTransforms.arraySize != count)
            {
                return false;
            }

            for (int i = 0; i < count; i++)
            {
                if (_jointTransforms.GetArrayElementAtIndex(i)
                        .FindPropertyRelative(JointIdField).intValue != i)
                {
                    return false;
                }
            }

            return true;
        }

        private void AutoMapJoints()
        {
            HandJointTransforms map = (HandJointTransforms)target;
            JointScratch scratch = CreateInstance<JointScratch>();

            try
            {
                SerializedObject scratchObject = new SerializedObject(scratch);
                SerializedProperty joints = scratchObject.FindProperty(nameof(JointScratch.Joints));

                HandJointsAutoPopulatorHelper.InitializeCollection(joints);
                HandJointsAutoPopulatorHelper.AutoMapJoints(joints, map.transform);
                scratchObject.ApplyModifiedProperties();

                NormalizeJointList();
                int count = Mathf.Min(_jointTransforms.arraySize, scratch.Joints.Length);
                for (int i = 0; i < count; i++)
                {
                    _jointTransforms.GetArrayElementAtIndex(i)
                        .FindPropertyRelative(TransformField).objectReferenceValue = scratch.Joints[i];
                }

                serializedObject.ApplyModifiedProperties();
                EditorUtility.SetDirty(map);
                EditorSceneManager.MarkSceneDirty(map.gameObject.scene);
            }
            catch (Exception e)
            {
                // The helper locates fingers by matching bone names, and dereferences what it finds.
                // A skeleton it cannot recognize throws rather than returning empty, so report that
                // as a mapping failure instead of letting it surface as a bare exception.
                Debug.LogError($"[{nameof(HandJointTransforms)}] Auto Map Joints failed on " +
                    $"'{map.name}'. The hierarchy may not use recognizable joint names. {e.Message}",
                    map);
            }
            finally
            {
                DestroyImmediate(scratch);
            }
        }
    }
}
