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

using System.Collections.Generic;
using System.Linq;
using Meta.XR.Interaction.Input;
using Oculus.Interaction;
using Oculus.Interaction.Editor;
using Oculus.Interaction.Grab;
using Oculus.Interaction.Grab.GrabSurfaces;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Handedness = Oculus.Interaction.Input.Handedness;
using HandJoint = Meta.XR.Interaction.Input.HandJoint;
using HandJointId = Oculus.Interaction.Input.HandJointId;
using HandSkeleton = Oculus.Interaction.Input.HandSkeleton;
using JointFreedom = Oculus.Interaction.Input.JointFreedom;
using EditorWorldSpace = Meta.XR.Interaction.Editor.EditorWorldSpace;

namespace Meta.XR.Interaction.Grab.Editor
{
    /// <summary>Explicit, Undo-aware authoring operations for scale-family endpoints.</summary>
    internal static class ScaleInterpolatedHandGrabPoseAuthoring
    {
        // Match the individual inspector's editor-only marker, which survives prefab serialization.
        private const int EmbeddedSurfaceEditorFlag = 1;

        /// <summary>Initializes only non-wrist joints, using the canonical parent-relative skeleton.</summary>
        internal static void FillDefaultFingers(HandData hand)
        {
            HandSkeleton skeleton = hand.Handedness == Handedness.Left
                ? HandSkeleton.DefaultLeftSkeleton : HandSkeleton.DefaultRightSkeleton;
            for (int i = (int)HandJointId.HandStart; i < (int)HandJointId.HandEnd; i++)
            {
                HandJointId id = (HandJointId)i;
                if (id != HandJointId.HandWristRoot)
                {
                    hand.SetJoint(id, new HandJoint(id, skeleton.joints[i].pose));
                }
            }
        }

        internal static ScaleInterpolatedHandGrabPose GetOwningFamily(IHandGrabPose provider)
        {
            return provider is MonoBehaviour behaviour && behaviour != null
                ? behaviour.transform.parent?.GetComponentInParent<ScaleInterpolatedHandGrabPose>(true) : null;
        }

        internal static HandGrabPose CreateDefaultKey(ScaleInterpolatedHandGrabPose family,
            float scale, Handedness handedness, bool supportBothHands = false)
        {
            if (!CanCreate(family))
            {
                return null;
            }
            Transform trackingSpace = EditorWorldSpace.Resolve(family.TrackingSpace);
            HandData hand = new HandData(handedness);
            hand.SetJointSpace(JointSpace.ParentSpace);
            FillDefaultFingers(hand);
            // A default key deliberately starts at the family object's wrist placement.
            Pose wrist = trackingSpace.InverseTransformPose(family.transform.GetPose());
            hand.SetJoint(HandJointId.HandWristRoot, new HandJoint(HandJointId.HandWristRoot, wrist));
            // Keep reference-size geometry; the key transform carries its authored size.
            return CreateKey(family, scale, hand, supportBothHands);
        }

        /// <summary>Selected distinct scale keys, with stable first-reference tie handling.</summary>
        internal readonly struct KeySelection
        {
            public HandGrabPose Lower { get; }
            public HandGrabPose Upper { get; }
            public float LowerScale { get; }
            public float UpperScale { get; }
            public float Factor { get; }
            public bool IsSingleScale => Lower == Upper;
            public HandGrabPose Template => Factor > 1f ? Upper : Lower;

            internal KeySelection(HandGrabPose lower, HandGrabPose upper,
                float lowerScale, float upperScale, float factor)
            {
                Lower = lower;
                Upper = upper;
                LowerScale = lowerScale;
                UpperScale = upperScale;
                Factor = factor;
            }
        }

        internal static bool TryGetKeyScale(ScaleInterpolatedHandGrabPose family,
            HandGrabPose pose, out float scale)
        {
            scale = 0f;
            if (family == null || pose == null)
            {
                return false;
            }
            float trackingSpaceScale = Mathf.Abs(EditorWorldSpace.Resolve(family.TrackingSpace).lossyScale.x);
            scale = Mathf.Abs(pose.transform.lossyScale.x) / trackingSpaceScale;
            return true;
        }

        internal static void RefreshEditorBindings(HandGrabPose pose)
        {
            SerializedObject serialized = new SerializedObject(pose);
            UnityEngine.Object external = serialized.FindProperty("_externalHand").objectReferenceValue;
            if (!ReferenceEquals(external, pose.ExternalHand as UnityEngine.Object))
            {
                pose.InjectOptionalExternalHand(external as IHand);
            }
            UnityEngine.Object surface = serialized.FindProperty("_surface").objectReferenceValue;
            if (!ReferenceEquals(surface, pose.Surface as UnityEngine.Object))
            {
                pose.InjectOptionalSurface(surface as IGrabSurface);
            }
            // Only published copies are refreshed; never rewrite an endpoint's authored joints.
            if (pose.HandData != null)
            {
                pose.RefreshHands();
            }
        }

        internal sealed class PoseData
        {
            internal ScaleInterpolatedHandGrabPose Family;
            internal Transform TrackingSpace;
            internal Handedness Handedness;
            internal readonly Dictionary<HandGrabPose, float> Scales = new Dictionary<HandGrabPose, float>();
            internal readonly List<HandGrabPose> Keys = new List<HandGrabPose>();
            internal readonly List<string> Diagnostics = new List<string>();
        }

        internal static PoseData GatherPoseData(ScaleInterpolatedHandGrabPose family,
            Handedness handedness, bool editMode = true)
        {
            PoseData data = new PoseData
            {
                Family = family,
                TrackingSpace = family != null ? EditorWorldSpace.Resolve(family.TrackingSpace) : null,
                Handedness = handedness
            };
            if (family == null)
            {
                return data;
            }
            HashSet<HandGrabPose> seen = new HashSet<HandGrabPose>();
            IReadOnlyList<HandGrabPose> poses = family.Poses ?? System.Array.Empty<HandGrabPose>();
            for (int i = 0; i < poses.Count; i++)
            {
                HandGrabPose pose = poses[i];
                if (pose == null)
                {
                    data.Diagnostics.Add($"HandGrabPose {i + 1} is null. Assign a pose or remove its reference.");
                    continue;
                }
                bool duplicate = !seen.Add(pose);
                bool hasScale = data.Scales.TryGetValue(pose, out float scale)
                    || TryGetKeyScale(family, pose, out scale);
                if (hasScale && !duplicate)
                {
                    data.Scales.Add(pose, scale);
                }
                if (editMode && !duplicate)
                {
                    RefreshEditorBindings(pose);
                }
                bool compatible = pose.HandData != null
                    && (pose.SupportedHands & (SupportedHandedness)(1 << (int)handedness)) != SupportedHandedness.None;
                if (editMode && !compatible)
                {
                    data.Diagnostics.Add($"{pose.name} does not support the selected preview hand.");
                }
                if (editMode && !hasScale)
                {
                    data.Diagnostics.Add($"{pose.name} has no tracking space.");
                }
                if (hasScale && compatible)
                {
                    // Transform-derived keys acquire tiny rounding differences after rotation.
                    bool duplicateScale = data.Keys.Exists(key => Mathf.Approximately(data.Scales[key], scale));
                    if (editMode && duplicateScale)
                    {
                        data.Diagnostics.Add($"{pose.name} duplicates compatible scale {scale:0.###}. "
                            + "The first compatible reference in list order wins.");
                    }
                    if (!duplicateScale)
                    {
                        int index = data.Keys.FindIndex(key => data.Scales[key] > scale);
                        data.Keys.Insert(index < 0 ? data.Keys.Count : index, pose);
                    }
                }
                if (GetOwningFamily(pose) != family)
                {
                    data.Diagnostics.Add($"{pose.name} is not owned by this nearest parent family. "
                        + "Move it under this family or remove its reference; Refresh Children excludes it.");
                }
                if (duplicate)
                {
                    data.Diagnostics.Add($"{pose.name} is referenced more than once. Remove the duplicate reference.");
                }
            }
            foreach (HandGrabPoseGroup group in family.GetComponentsInParent<HandGrabPoseGroup>(true))
            {
                SerializedProperty providers = new SerializedObject(group).FindProperty("_handGrabPoses");
                for (int i = 0; i < providers.arraySize; i++)
                {
                    if (providers.GetArrayElementAtIndex(i).objectReferenceValue is HandGrabPose candidate
                        && seen.Contains(candidate))
                    {
                        data.Diagnostics.Add($"{candidate.name} is also registered in {group.name}'s pose group. "
                            + "Remove the HandGrabPose from the group and register only this family.");
                    }
                }
            }
            if (family.GetComponents<MonoBehaviour>().Count(component =>
                component is HandGrabPose || component is ScaleInterpolatedHandGrabPose) > 1)
            {
                data.Diagnostics.Add("Multiple pose providers share this GameObject. Put the family on a child "
                    + "of the group so root provider discovery is unambiguous.");
            }
            return data;
        }

        internal static bool TrySelectKeys(ScaleInterpolatedHandGrabPose family, float scale,
            Handedness handedness, out KeySelection selection, out string error)
        {
            return TrySelectKeys(GatherPoseData(family, handedness), scale, out selection, out error);
        }

        internal static bool TrySelectKeys(PoseData data, float scale,
            out KeySelection selection, out string error)
        {
            selection = default;
            error = data.TrackingSpace == null
                ? "No scale family is available for previewing or creating keys."
                : data.Keys.Count == 0 ? "No compatible HandGrabPoses are available for this hand." : null;
            if (error != null)
            {
                return false;
            }
            List<HandGrabPose> keys = data.Keys;
            int upper = keys.FindIndex(key => data.Scales[key] >= scale
                || Mathf.Approximately(data.Scales[key], scale));
            if (upper < 0)
            {
                upper = keys.Count - 1;
            }
            int lower = Mathf.Max(0, upper - 1);
            if (Mathf.Approximately(data.Scales[keys[upper]], scale))
            {
                lower = upper;
            }
            else if (upper == 0 && keys.Count > 1)
            {
                upper = 1;
            }
            float lowerScale = data.Scales[keys[lower]];
            float upperScale = data.Scales[keys[upper]];
            float factor = lower == upper ? 0f : (scale - lowerScale) / (upperScale - lowerScale);
            selection = new KeySelection(keys[lower], keys[upper], lowerScale, upperScale, factor);
            return true;
        }

        /// <summary>Evaluates editor-only extrapolation, optionally keeping reference-size geometry.</summary>
        internal static bool TryEvaluate(ScaleInterpolatedHandGrabPose family, float scale,
            Handedness handedness, bool referenceSize, HandData destination,
            out KeySelection selection, out string error)
        {
            return TryEvaluate(GatherPoseData(family, handedness), scale, referenceSize,
                destination, out selection, out error);
        }

        internal static bool TryEvaluate(PoseData data, float scale, bool referenceSize,
            HandData destination, out KeySelection selection, out string error)
        {
            if (!TrySelectKeys(data, scale, out selection, out error))
            {
                return false;
            }
            if (!data.Family.TryBlendHandData(referenceSize ? 1f : scale,
                destination, selection.Lower, selection.Upper, selection.Factor,
                data.Handedness, data.TrackingSpace))
            {
                error = "Could not hydrate the selected authored endpoints into the preview destination.";
                return false;
            }
            if (!HasFiniteGeometry(destination))
            {
                error = "Endpoint evaluation or extrapolation produced non-finite hand geometry.";
                return false;
            }
            return true;
        }

        private static bool HasFiniteGeometry(HandData data)
        {
            for (int i = (int)HandJointId.HandStart; i < (int)HandJointId.HandEnd; i++)
            {
                HandJoint joint = data.GetJoint((HandJointId)i);
                if (joint.HasPose)
                {
                    Pose pose = joint.Pose.Value;
                    if (!IsFinite(pose.position.x) || !IsFinite(pose.position.y) || !IsFinite(pose.position.z)
                        || !IsFinite(pose.rotation.x) || !IsFinite(pose.rotation.y)
                        || !IsFinite(pose.rotation.z) || !IsFinite(pose.rotation.w))
                    {
                        return false;
                    }
                }
                if (joint.HasRadius && !IsFinite(joint.Radius.Value))
                {
                    return false;
                }
            }
            return true;
        }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        internal static HandGrabPose CreatePreviewKey(ScaleInterpolatedHandGrabPose family,
            float scale, Handedness handedness)
        {
            // Baked geometry must be independent of every preview and endpoint buffer.
            HandData data = new HandData(handedness);
            if (!TryEvaluate(family, scale, handedness, true,
                data, out KeySelection selection, out _))
            {
                return null;
            }
            return CreateKey(family, scale, data,
                selection.Template.SupportedHands == SupportedHandedness.Both, selection);
        }

        internal static bool SetKeyScale(ScaleInterpolatedHandGrabPose family, HandGrabPose pose, float scale)
        {
            if (!CanCreate(family) || pose == null)
            {
                return false;
            }
            Transform trackingSpace = EditorWorldSpace.Resolve(family.TrackingSpace);
            float parentScale = pose.transform.parent != null
                ? Mathf.Abs(pose.transform.parent.lossyScale.x) : 1f;
            float localScale = scale * (Mathf.Abs(trackingSpace.lossyScale.x) / parentScale);
            Undo.RecordObject(pose.transform, "Edit Hand Grab Key Scale");
            pose.transform.localScale = Vector3.one * localScale;
            Commit(pose.transform);
            return true;
        }

        internal static void RefreshChildren(ScaleInterpolatedHandGrabPose family)
        {
            List<HandGrabPose> poses = family.GetComponentsInChildren<HandGrabPose>(true)
                .Where(pose => GetOwningFamily(pose) == family).ToList();
            Undo.RecordObject(family, "Refresh Hand Grab Scale Keys");
            family.InjectAllScaleInterpolatedHandGrabPose(family.TrackingSpace, poses);
            Commit(family);
        }

        /// <summary>Removes a reference only. The endpoint and its surfaces remain intact.</summary>
        internal static void RemoveKey(ScaleInterpolatedHandGrabPose family, int index)
        {
            List<HandGrabPose> poses = CopyKeys(family);
            if (index < 0 || index >= poses.Count)
            {
                return;
            }
            Undo.RecordObject(family, "Remove Hand Grab Key Reference");
            poses.RemoveAt(index);
            family.InjectAllScaleInterpolatedHandGrabPose(family.TrackingSpace, poses);
            Commit(family);
        }

        internal static bool CanCreate(ScaleInterpolatedHandGrabPose family)
        {
            return family != null;
        }

        private static HandGrabPose CreateKey(ScaleInterpolatedHandGrabPose family, float scale,
            HandData hand, bool both, KeySelection selection = default)
        {
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Create Hand Grab Scale Key");
            try
            {
                GameObject go = new GameObject($"Hand Grab Key {scale:0.###}");
                SceneManager.MoveGameObjectToScene(go, family.gameObject.scene);
                Undo.RegisterCreatedObjectUndo(go, "Create Hand Grab Scale Key");
                Undo.SetTransformParent(go.transform, family.transform, "Parent Hand Grab Scale Key");
                HandGrabPose pose = Undo.AddComponent<HandGrabPose>(go);
                Undo.RecordObjects(new UnityEngine.Object[] { pose, go.transform, family },
                    "Initialize Hand Grab Scale Key");
                Transform trackingSpace = EditorWorldSpace.Resolve(family.TrackingSpace);
                Pose wrist = hand.GetJoint(HandJointId.HandWristRoot).Pose.Value;
                go.transform.SetPose(trackingSpace.TransformPose(wrist));
                // Encode the key size relative to the family's tracking space.
                float parentScale = Mathf.Abs(family.transform.lossyScale.x);
                go.transform.localScale = Vector3.one * (scale
                    * (Mathf.Abs(trackingSpace.lossyScale.x) / parentScale));
                // The hidden world-space fallback must never become a serialized reference.
                pose.InjectAllHandGrabPose(family.TrackingSpace, hand);
                pose.InjectOptionalMirroring(both,
                    selection.Template?.MirrorPlaneNormal ?? Vector3.right);
                if (selection.Lower != null)
                {
                    HandGrabPose template = selection.Template;
                    pose.InjectOptionalFingersFreedom(template.FingersFreedom != null
                        ? (JointFreedom[])template.FingersFreedom.Clone() : null);
                    pose.InjectOptionalScoreModifier(PoseMeasureParameters.Lerp(
                        selection.Lower.ScoreModifier, selection.Upper.ScoreModifier, selection.Factor));
                    pose.InjectOptionalSlideStrength(Mathf.LerpUnclamped(
                        selection.Lower.SlideStrength, selection.Upper.SlideStrength, selection.Factor));
                    CopyTemplateSurface(template, pose);
                }
                List<HandGrabPose> poses = CopyKeys(family);
                poses.Add(pose);
                Undo.RecordObject(family, "Insert Hand Grab Scale Key");
                family.InjectAllScaleInterpolatedHandGrabPose(family.TrackingSpace, poses);
                Commit(go.transform);
                Commit(pose);
                Commit(family);
                return pose;
            }
            finally
            {
                Undo.CollapseUndoOperations(group);
            }
        }

        private static void CopyTemplateSurface(HandGrabPose template, HandGrabPose destination)
        {
            SerializedObject source = new SerializedObject(template);
            UnityEngine.Object reference = source.FindProperty("_surface").objectReferenceValue;
            if (reference is MonoBehaviour surface
                && IsOwnedEmbeddedSurface(template, surface))
            {
                MonoBehaviour copy = (MonoBehaviour)Undo.AddComponent(destination.gameObject, surface.GetType());
                Undo.RecordObject(copy, "Copy Embedded Grab Surface");
                EditorUtility.CopySerialized(surface, copy);
                HandGrabPoseEditor.ConfigureEmbeddedSurface(copy, destination.TrackingSpace);
                Commit(copy);
                reference = copy;
            }
            Undo.RecordObject(destination, "Set Grab Surface Template");
            destination.InjectOptionalSurface(reference as IGrabSurface);
        }

        private static bool IsOwnedEmbeddedSurface(HandGrabPose pose, MonoBehaviour surface)
        {
            if (pose == null || surface == null || surface.gameObject != pose.gameObject)
            {
                return false;
            }
            System.Type type = surface.GetType();
            if (type != typeof(SphereGrabSurface) && type != typeof(CylinderGrabSurface)
                && type != typeof(BoxGrabSurface))
            {
                return false;
            }
            SerializedProperty editorHideFlags = new SerializedObject(surface).FindProperty("m_EditorHideFlags");
            return (surface.hideFlags & HideFlags.HideInInspector) != 0
                || (editorHideFlags != null && (editorHideFlags.intValue & EmbeddedSurfaceEditorFlag) != 0);
        }

        private static List<HandGrabPose> CopyKeys(ScaleInterpolatedHandGrabPose family)
        {
            return family.Poses != null
                ? new List<HandGrabPose>(family.Poses)
                : new List<HandGrabPose>();
        }

        private static void Commit(UnityEngine.Object value)
        {
            PrefabUtility.RecordPrefabInstancePropertyModifications(value);
            EditorUtility.SetDirty(value);
            if (value is HandGrabPose pose)
            {
                pose.NotifyHandUpdated();
            }
            SceneView.RepaintAll();
        }
    }
}
