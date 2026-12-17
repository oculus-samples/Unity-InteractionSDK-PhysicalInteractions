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

using Meta.XR.Interaction.Input;
using System;
using Oculus.Interaction;
using Oculus.Interaction.Editor;
using Meta.XR.Interaction.Grab.GrabSurfaces;
using Meta.XR.Interaction.Grab.GrabSurfaces.Editor;
using IGrabSurface = Oculus.Interaction.Grab.GrabSurfaces.IGrabSurface;
using UnityEditor;
using UnityEngine;
using Constants = Oculus.Interaction.Input.Constants;
using FingersMetadata = Oculus.Interaction.Input.FingersMetadata;
using HandFinger = Oculus.Interaction.Input.HandFinger;
using Handedness = Oculus.Interaction.Input.Handedness;
using HandJoint = Meta.XR.Interaction.Input.HandJoint;
using HandJointId = Oculus.Interaction.Input.HandJointId;
using HandJointUtils = Oculus.Interaction.Input.HandJointUtils;
using HandSkeleton = Oculus.Interaction.Input.HandSkeleton;
using JointFreedom = Oculus.Interaction.Input.JointFreedom;
using EditorWorldSpace = Meta.XR.Interaction.Editor.EditorWorldSpace;

namespace Meta.XR.Interaction.Grab.Editor
{
    /// <summary>
    /// Inspector for <see cref="HandGrabPose"/>. Authors the pose's <see cref="HandData"/> through
    /// a ghost hand: the wrist follows the GameObject transform and the fingers are rotated with
    /// scene handles or per-joint Euler fields.
    /// </summary>
    [CustomEditor(typeof(HandGrabPose))]
    public class HandGrabPoseEditor : SimplifiedEditor
    {
        private enum MirrorPlaneMode
        {
            YZ,
            XZ,
            XY,
            Custom
        }

        private enum SurfaceMode
        {
            None,
            Sphere,
            Cylinder,
            Box,
            Custom
        }

        private const string HandSourceField = "_externalHand";
        private const string TrackingSpaceField = "_trackingSpace";
        private const string HandDataField = "_handData";
        private const string SupportedHandednessField = "_supportedHandedness";
        private const string MirrorPlaneNormalField = "_mirrorPlaneNormal";
        private const string FingersFreedomField = "_fingersFreedom";
        private const string ScoringModifierField = "_scoringModifier";
        private const string SurfaceField = "_surface";
        private const string SlideStrengthField = "_slideStrength";
        private const string ObjectHideFlagsField = "m_ObjectHideFlags";
        private const string EditorHideFlagsField = "m_EditorHideFlags";
        private const string RelativeToField = "_relativeTo";

        // Prefab serialization strips Object.hideFlags, but preserves this editor-only field.
        private const int EmbeddedSurfaceEditorFlag = 1;

        private const float GizmoScale = 0.005f;
        private const float SurfaceMarkerRadius = 0.01f;
        private const float PositionTolerance = 1e-6f;
        private const float RotationTolerance = 1e-6f;
        private const float FingerLineAlpha = 0.35f;
        private const float JointDotScale = 0.25f;

        private static readonly Color FreeColor = new Color(0.2f, 0.85f, 0.3f, 1f);
        private static readonly Color ConstrainedColor = new Color(1f, 0.85f, 0.1f, 1f);
        private static readonly Color LockedColor = new Color(0.9f, 0.15f, 0.15f, 1f);

        private static readonly GUIContent[] EditModes =
        {
            new GUIContent("Edit Fingers"),
            new GUIContent("Follow Surface"),
            new GUIContent("Collide Fingers")
        };
        private const int EditFingersMode = 0;
        private const int FollowSurfaceMode = 1;
        private const int CollideFingersMode = 2;

        private HandGrabPose _handGrabPose;
        private HandGrabPoseGhost _ghost;
        private HandGrabPoseGhost _mirroredGhost;
        private Handedness _ghostHandedness;
        private readonly HandData _fingerEditScratch = new HandData();
        private readonly HandData _externalRotations = new HandData();
        private readonly bool[] _enabledEditModes = new bool[EditModes.Length];
        private IHand _observedExternalHand;
        private IHand _subscribedExternalHand;
        private bool _observingInPlayMode;
        private Matrix4x4 _poseTransformMatrix;
        private Matrix4x4 _trackingSpaceMatrix;

        private HandGrabPoseCollisionHand _collisionHand;
        private bool _handlingUndoRedo;

        private bool HasCollisionPreview => _collisionHand != null
            && ReferenceEquals(_handGrabPose.ExternalHand, _collisionHand);

        private JointFreedom DisplayFingerFreedom(int finger) => HasCollisionPreview
            ? _collisionHand.FingersFreedom[finger] : _handGrabPose.FingersFreedom[finger];

        private SerializedProperty _mirrorPlaneNormalProperty;
        private SerializedProperty _fingersFreedomProperty;
        private SerializedProperty _surfaceProperty;
        private UnityEditor.Editor _surfaceEditor;
        private MonoBehaviour _embeddedSurface;

        private MirrorPlaneMode _mirrorPlaneMode;
        private bool _pendingCustomSurface;
        private int _editMode = EditFingersMode;
        private bool _rotationsFoldout;

        private bool HasExternalHand => _handGrabPose != null && _handGrabPose.ExternalHand != null
            && !ReferenceEquals(_handGrabPose.ExternalHand, _collisionHand);

        protected override void OnEnable()
        {
            if (!target)
            {
                return;
            }

            base.OnEnable();

            _handGrabPose = (HandGrabPose)target;
            _editorDrawer.Hide(HandDataField, SupportedHandednessField, MirrorPlaneNormalField,
                            FingersFreedomField);
            _mirrorPlaneNormalProperty = serializedObject.FindProperty(MirrorPlaneNormalField);
            _mirrorPlaneMode = GetMirrorPlaneMode(_mirrorPlaneNormalProperty.vector3Value);
            _fingersFreedomProperty = serializedObject.FindProperty(FingersFreedomField);
            _surfaceProperty = serializedObject.FindProperty(SurfaceField);
            _editorDrawer.Draw(HandSourceField, DrawHandSource);
            _editorDrawer.Draw(TrackingSpaceField, DrawTrackingSpace);
            _editorDrawer.Draw(ScoringModifierField, DrawScoringModifier);
            _editorDrawer.Draw(SurfaceField, SlideStrengthField, DrawSurface);

            Undo.undoRedoPerformed += HandleUndoRedo;
            EditorApplication.playModeStateChanged += HandlePlayModeStateChanged;
            _handGrabPose.WhenHandUpdated += HandlePoseUpdated;
            EditorApplication.update += RefreshEditorPose;
            AssemblyReloadEvents.beforeAssemblyReload += CleanupExternalObservation;
            RefreshExternalObservation();
            SyncTrackingSpace();
            SyncSurfaceRelativeTo();
            if (!Application.isPlaying)
            {
                _handGrabPose.RefreshHands();
            }
        }

        protected override void OnDisable()
        {
            MonoBehaviour orphanedSurface = _embeddedSurface;

            base.OnDisable();
            Undo.undoRedoPerformed -= HandleUndoRedo;
            CleanupExternalObservation();
            DestroyGhost();
            DestroySurfaceEditor();

            if (orphanedSurface != null)
            {
                EditorApplication.delayCall += () =>
                {
                    if (orphanedSurface != null
                        && orphanedSurface.GetComponent<HandGrabPose>() == null)
                    {
                        Undo.DestroyObjectImmediate(orphanedSurface);
                    }
                };
            }
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            RefreshEditorPose();
            SyncTrackingSpace();
            base.OnInspectorGUI();

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Hand Pose", EditorStyles.boldLabel);

            if (HasExternalHand)
            {
                DrawExternalHandPose();
                return;
            }

            Transform trackingSpace = ResolveTrackingSpace();
            SupportedHandedness handedness = GetHandedness();
            HandData hand = null;
            if (handedness != SupportedHandedness.None)
            {
                PrepareAuthoredHand(trackingSpace);
                hand = GetDisplayedHand();
            }
            DrawHandedness(trackingSpace);

            if (handedness == SupportedHandedness.None)
            {
                return;
            }

            if (handedness == SupportedHandedness.Both)
            {
                DrawMirrorPlane();
            }
            DrawFingersFreedom();
            DrawJointRotations(hand);

            DrawEditModes();
        }

        public void OnSceneGUI()
        {
            if (_handGrabPose == null)
            {
                return;
            }

            RefreshEditorPose();
            SyncTrackingSpace();
            DrawEmbeddedSurfaceSceneGUI();
            if (!HasEffectiveSkeleton())
            {
                DestroyGhost();
                return;
            }

            Transform trackingSpace = ResolveTrackingSpace();
            PrepareAuthoredHand(trackingSpace);
            HandData hand = GetDisplayedHand();
            EnsureGhosts();
            if (_ghost == null)
            {
                return;
            }

            IGrabSurface surface = CurrentSurface();
            if (_editMode == FollowSurfaceMode && surface != null)
            {
                GhostFollowSurface(surface, trackingSpace);
            }
            else
            {
                RefreshPoseGhosts(trackingSpace);
                if (!HasExternalHand)
                {
                    GhostEditFingers(hand);
                }
            }
        }

        #region Finger Collision

        private void DrawEditModes()
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Interactive Edition (Editor only)", EditorStyles.boldLabel);
            bool hasExternalHand = HasExternalHand;
            _enabledEditModes[EditFingersMode] = !hasExternalHand;
            _enabledEditModes[FollowSurfaceMode] = CurrentSurface() != null;
            _enabledEditModes[CollideFingersMode] = !hasExternalHand && !Application.isPlaying;
            SetEditMode(GUILayout.Toolbar(_editMode, EditModes, _enabledEditModes, GUI.skin.button));
            if (_editMode == FollowSurfaceMode && !_enabledEditModes[FollowSurfaceMode])
            {
                SetEditMode(EditFingersMode);
            }
        }

        private void SetEditMode(int mode)
        {
            if (mode == _editMode || mode < EditFingersMode || mode >= EditModes.Length
                || (mode == FollowSurfaceMode && CurrentSurface() == null)
                || (mode == CollideFingersMode && (HasExternalHand || Application.isPlaying)))
            {
                return;
            }
            EndCollisionSession();
            _editMode = mode;
            if (mode == CollideFingersMode)
            {
                _collisionHand = new HandGrabPoseCollisionHand(_handGrabPose,
                    _handGrabPose.TrackingSpace, _handGrabPose.transform);
                RefreshCollisionPose(force: true);
            }
            else
            {
                if (!HasExternalHand)
                {
                    _handGrabPose.RefreshHands();
                }
                if (mode == EditFingersMode)
                {
                    RefreshPoseGhosts(ResolveTrackingSpace());
                }
            }
            Repaint();
            SceneView.RepaintAll();
        }

        private void RefreshCollisionPose(bool force = false)
        {
            if (_collisionHand == null)
            {
                return;
            }
            if (HasExternalHand || Application.isPlaying)
            {
                DetachCollisionHand();
                HandlePoseUpdated();
                return;
            }
            HandData authored = _handGrabPose.HandData;
            if (!authored.GetJoint(HandJointId.HandWristRoot).HasPose)
            {
                DetachCollisionHand();
                HandlePoseUpdated();
                return;
            }
            Transform trackingSpace = ResolveTrackingSpace();
            Matrix4x4 poseTransformMatrix = _handGrabPose.transform.localToWorldMatrix;
            Matrix4x4 trackingSpaceMatrix = trackingSpace.localToWorldMatrix;
            if (!force && _poseTransformMatrix == poseTransformMatrix
                && _trackingSpaceMatrix == trackingSpaceMatrix
                && _collisionHand.CollisionRoot == _handGrabPose.TrackingSpace)
            {
                return;
            }

            PrepareAuthoredHand(trackingSpace);
            _poseTransformMatrix = poseTransformMatrix;
            _trackingSpaceMatrix = trackingSpaceMatrix;
            _collisionHand.CollisionRoot = _handGrabPose.TrackingSpace;
            _collisionHand.TryUpdate();
            _handGrabPose.InjectOptionalExternalHand(_collisionHand);
            HandlePoseUpdated();
        }

        private void DetachCollisionHand()
        {
            if (ReferenceEquals(_handGrabPose.ExternalHand, _collisionHand))
            {
                _handGrabPose.InjectOptionalExternalHand(null);
            }
        }

        private void EndCollisionSession(bool bake = true)
        {
            if (_collisionHand == null)
            {
                return;
            }
            try
            {
                if (_handGrabPose == null)
                {
                    return;
                }
                if (bake)
                {
                    // Deselect/exit may arrive before the next editor tick.
                    RefreshCollisionPose(force: true);
                }
                if (!bake || !HasCollisionPreview)
                {
                    return;
                }
                DetachCollisionHand();
                HandData authored = _handGrabPose.HandData;
                HandData solved = _collisionHand.HandData;
                solved.SetJointSpace(authored.JointSpace);
                if (!CollisionPublicationChanged(authored, solved))
                {
                    return;
                }
                Undo.IncrementCurrentGroup();
                Undo.RegisterCompleteObjectUndo(_handGrabPose, "Collide Fingers");
                authored.CopyFrom(solved);
                for (int finger = 0; finger < Constants.NUM_FINGERS; finger++)
                {
                    _handGrabPose.FingersFreedom[finger] = _collisionHand.FingersFreedom[finger];
                }
                _editMode = EditFingersMode;
                Commit();
            }
            finally
            {
                if (_handGrabPose != null)
                {
                    DetachCollisionHand();
                }
                _collisionHand?.Dispose();
                _collisionHand = null;
                _editMode = EditFingersMode;
            }
        }

        private bool CollisionPublicationChanged(HandData authored, HandData solved)
        {
            if (authored.Handedness != solved.Handedness)
            {
                return true;
            }
            for (int i = (int)HandJointId.HandStart; i < (int)HandJointId.HandEnd; i++)
            {
                HandJoint a = authored.GetJoint((HandJointId)i);
                HandJoint b = solved.GetJoint((HandJointId)i);
                if (a.Id != b.Id || a.HasPose != b.HasPose || !Nullable.Equals(a.Radius, b.Radius)
                    || (a.HasPose && !Approximately(a.Pose.Value, b.Pose.Value)))
                {
                    return true;
                }
            }
            for (int i = 0; i < Constants.NUM_FINGERS; i++)
            {
                if (_handGrabPose.FingersFreedom[i] != _collisionHand.FingersFreedom[i])
                {
                    return true;
                }
            }
            return false;
        }

        private void HandlePlayModeStateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingEditMode)
            {
                EndCollisionSession();
            }
        }

        #endregion

        #region Inspector

        private void DrawHandSource(SerializedProperty sourceProperty)
        {
            EditorGUI.BeginChangeCheck();
            EditorGUILayout.PropertyField(sourceProperty);
            if (sourceProperty.objectReferenceValue == null && HasExternalHand)
            {
                EditorGUILayout.LabelField("Injected Hand", _handGrabPose.ExternalHand.GetType().Name);
            }
            if (EditorGUI.EndChangeCheck())
            {
                serializedObject.ApplyModifiedProperties();
                RefreshExternalObservation();
                SceneView.RepaintAll();
                GUIUtility.ExitGUI();
            }
        }

        private void DrawTrackingSpace(SerializedProperty trackingSpaceProperty)
        {
            EditorGUILayout.PropertyField(trackingSpaceProperty);
        }

        private void DrawExternalHandPose()
        {
            HandData hand = _handGrabPose.HandData;
            DrawHandedness(ResolveTrackingSpace());
            if (_handGrabPose.SupportedHands == SupportedHandedness.Both
                || _handGrabPose.HandData.Handedness != _handGrabPose.ExternalHand.HandData.Handedness)
            {
                DrawMirrorPlane();
            }
            DrawFingersFreedom();
            if (HasEffectiveSkeleton())
            {
                DrawJointRotations(hand);
            }
            else
            {
                DestroyGhost();
                EditorGUILayout.HelpBox("The external hand has no valid pose. Authored data is preserved.",
                    MessageType.Info);
            }

            DrawEditModes();
        }

        private static void DrawScoringModifier(SerializedProperty scoringModifierProperty)
        {
            SerializedProperty rotationWeight =
                scoringModifierProperty.FindPropertyRelative("_positionRotationWeight");

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Pose Scoring", EditorStyles.boldLabel);
            rotationWeight.floatValue = EditorGUILayout.Slider(
                new GUIContent("Position / Rotation",
                    "0 prioritizes positional distance; 1 prioritizes rotational alignment."),
                rotationWeight.floatValue, 0f, 1f);

            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(EditorGUIUtility.labelWidth);
                EditorGUILayout.LabelField("Position", EditorStyles.miniLabel);
                GUILayout.FlexibleSpace();
                EditorGUILayout.LabelField("Rotation", EditorStyles.miniLabel,
                    GUILayout.Width(50f));
            }
        }

        private void DrawSurface(SerializedProperty surfaceProperty,
            SerializedProperty slideStrengthProperty)
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Grab Surface", EditorStyles.boldLabel);

            SurfaceMode mode = GetSurfaceMode();
            EditorGUI.BeginChangeCheck();
            SurfaceMode requestedMode = (SurfaceMode)EditorGUILayout.EnumPopup("Surface Type", mode);
            if (EditorGUI.EndChangeCheck())
            {
                SetSurfaceMode(requestedMode);
                GUIUtility.ExitGUI();
            }

            if (mode == SurfaceMode.Custom)
            {
                EditorGUI.BeginChangeCheck();
                EditorGUILayout.PropertyField(surfaceProperty);
                if (EditorGUI.EndChangeCheck())
                {
                    _pendingCustomSurface = false;
                    SyncSurfaceRelativeTo();
                }
            }
            else if (IsEmbeddedMode(mode))
            {
                SyncSurfaceRelativeTo();
                EnsureSurfaceEditor();
                if (_surfaceEditor != null)
                {
                    _surfaceEditor.serializedObject.Update();
                    EditorGUI.indentLevel++;
                    try
                    {
                        DrawPropertiesExcluding(_surfaceEditor.serializedObject,
                            "m_Script", "_relativeTo");
                    }
                    finally
                    {
                        EditorGUI.indentLevel--;
                    }

                    if (_surfaceEditor.serializedObject.ApplyModifiedProperties())
                    {
                        SceneView.RepaintAll();
                    }
                }
            }

            if (mode != SurfaceMode.None)
            {
                EditorGUILayout.PropertyField(slideStrengthProperty);
            }
        }

        private SurfaceMode GetSurfaceMode()
        {
            UnityEngine.Object surfaceObject = _surfaceProperty.objectReferenceValue;
            if (surfaceObject == null)
            {
                _embeddedSurface = null;
                return _pendingCustomSurface ? SurfaceMode.Custom : SurfaceMode.None;
            }

            if (surfaceObject is MonoBehaviour surface
                && surface.gameObject == _handGrabPose.gameObject
                && ((surface.hideFlags & HideFlags.HideInInspector) != 0
                    || HasEmbeddedSurfaceMarker(surface)
                    || surface == _embeddedSurface))
            {
                SurfaceMode embeddedMode = ModeOf(surface.GetType());
                if (embeddedMode != SurfaceMode.None)
                {
                    _embeddedSurface = surface;
                    return embeddedMode;
                }
            }

            _embeddedSurface = null;
            _pendingCustomSurface = false;
            return SurfaceMode.Custom;
        }

        private static bool IsEmbeddedMode(SurfaceMode mode)
        {
            return mode == SurfaceMode.Sphere
                || mode == SurfaceMode.Cylinder
                || mode == SurfaceMode.Box;
        }

        private static SurfaceMode ModeOf(Type surfaceType)
        {
            return surfaceType switch
            {
                _ when surfaceType == typeof(SphereGrabSurface) => SurfaceMode.Sphere,
                _ when surfaceType == typeof(CylinderGrabSurface) => SurfaceMode.Cylinder,
                _ when surfaceType == typeof(BoxGrabSurface) => SurfaceMode.Box,
                _ => SurfaceMode.None
            };
        }

        private static bool HasEmbeddedSurfaceMarker(MonoBehaviour surface)
        {
            SerializedObject surfaceObject = new SerializedObject(surface);
            SerializedProperty editorHideFlags = surfaceObject.FindProperty(EditorHideFlagsField);
            return editorHideFlags != null
                && (editorHideFlags.intValue & EmbeddedSurfaceEditorFlag) != 0;
        }

        private void SetSurfaceMode(SurfaceMode requestedMode)
        {
            SurfaceMode currentMode = GetSurfaceMode();
            if (requestedMode == currentMode)
            {
                return;
            }

            MonoBehaviour referencedSurface = CurrentSurface() as MonoBehaviour;
            MonoBehaviour previousSurface = IsEmbeddedMode(currentMode) ? _embeddedSurface : null;
            bool adoptReferencedSurface = currentMode == SurfaceMode.Custom
                && IsSurfaceForMode(referencedSurface, requestedMode);
            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Set Grab Surface");

            try
            {
                if (previousSurface != null)
                {
                    DestroySurfaceEditor();
                    Undo.DestroyObjectImmediate(previousSurface);
                    _embeddedSurface = null;
                }

                serializedObject.Update();
                _surfaceProperty.objectReferenceValue = null;
                serializedObject.ApplyModifiedProperties();
                _pendingCustomSurface = requestedMode == SurfaceMode.Custom;

                MonoBehaviour newSurface = adoptReferencedSurface
                    ? referencedSurface
                    : AddEmbeddedSurface(requestedMode);
                if (newSurface != null)
                {
                    Undo.RecordObject(newSurface, "Set Grab Surface");
                    ConfigureEmbeddedSurface(newSurface,
                        HasExternalHand ? ResolveTrackingSpace() : _handGrabPose.TrackingSpace);
                    EditorUtility.SetDirty(newSurface);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(newSurface);

                    serializedObject.Update();
                    _surfaceProperty.objectReferenceValue = newSurface;
                    serializedObject.ApplyModifiedProperties();
                    _embeddedSurface = newSurface;
                    _pendingCustomSurface = false;
                }

                Commit();
            }
            finally
            {
                Undo.CollapseUndoOperations(undoGroup);
            }
        }

        private MonoBehaviour AddEmbeddedSurface(SurfaceMode mode)
        {
            return mode switch
            {
                SurfaceMode.Sphere => Undo.AddComponent<SphereGrabSurface>(_handGrabPose.gameObject),
                SurfaceMode.Cylinder => Undo.AddComponent<CylinderGrabSurface>(_handGrabPose.gameObject),
                SurfaceMode.Box => Undo.AddComponent<BoxGrabSurface>(_handGrabPose.gameObject),
                _ => null
            };
        }

        private bool IsSurfaceForMode(MonoBehaviour surface, SurfaceMode mode)
        {
            if (surface == null || surface.gameObject != _handGrabPose.gameObject)
            {
                return false;
            }

            return IsEmbeddedMode(mode) && ModeOf(surface.GetType()) == mode;
        }

        internal static void ConfigureEmbeddedSurface(MonoBehaviour surface, Transform trackingSpace)
        {
            SerializedObject surfaceObject = new SerializedObject(surface);
            surfaceObject.Update();
            AddFlags(surfaceObject.FindProperty(ObjectHideFlagsField), (int)HideFlags.HideInInspector);
            AddFlags(surfaceObject.FindProperty(EditorHideFlagsField), EmbeddedSurfaceEditorFlag);
            SerializedProperty relativeToProperty = surfaceObject.FindProperty(RelativeToField);
            relativeToProperty.objectReferenceValue = trackingSpace;
            surfaceObject.ApplyModifiedProperties();
        }

        private void SyncSurfaceRelativeTo()
        {
            SurfaceMode mode = GetSurfaceMode();
            bool embedded = IsEmbeddedMode(mode);
            MonoBehaviour surface = embedded ? _embeddedSurface : CurrentSurface() as MonoBehaviour;
            if (surface == null || EditorUtility.IsPersistent(surface)
                || (HasExternalHand && (!embedded || ReferenceEquals(surface, _handGrabPose.ExternalHand))))
            {
                return;
            }

            SerializedObject surfaceObject = new SerializedObject(surface);
            surfaceObject.Update();
            bool surfaceChanged = false;
            if (embedded)
            {
                surfaceChanged |= AddFlags(surfaceObject.FindProperty(ObjectHideFlagsField),
                    (int)HideFlags.HideInInspector);
                surfaceChanged |= AddFlags(surfaceObject.FindProperty(EditorHideFlagsField),
                    EmbeddedSurfaceEditorFlag);
            }

            // Custom surfaces are user-owned, so only an unassigned _relativeTo is filled in.
            SerializedProperty relativeToProperty = surfaceObject.FindProperty(RelativeToField);
            Transform relativeTo = HasExternalHand ? ResolveTrackingSpace() : _handGrabPose.TrackingSpace;
            if (relativeToProperty != null
                && relativeToProperty.propertyType == SerializedPropertyType.ObjectReference
                && relativeToProperty.objectReferenceValue != relativeTo
                && (embedded || relativeToProperty.objectReferenceValue == null))
            {
                relativeToProperty.objectReferenceValue = relativeTo;
                surfaceChanged = true;
            }

            if (surfaceChanged)
            {
                if (_handlingUndoRedo)
                {
                    surfaceObject.ApplyModifiedPropertiesWithoutUndo();
                }
                else
                {
                    surfaceObject.ApplyModifiedProperties();
                }
                EditorUtility.SetDirty(surface);
                PrefabUtility.RecordPrefabInstancePropertyModifications(surface);
                SceneView.RepaintAll();
            }
        }

        private static bool AddFlags(SerializedProperty property, int flags)
        {
            int value = property.intValue | flags;
            if (property.intValue == value)
            {
                return false;
            }

            property.intValue = value;
            return true;
        }

        private void EnsureSurfaceEditor()
        {
            if (_embeddedSurface == null)
            {
                DestroySurfaceEditor();
                return;
            }

            UnityEditor.Editor.CreateCachedEditor(_embeddedSurface, null, ref _surfaceEditor);
        }

        private void DestroySurfaceEditor()
        {
            if (_surfaceEditor != null)
            {
                DestroyImmediate(_surfaceEditor);
                _surfaceEditor = null;
            }
        }

        private void DrawMirrorPlane()
        {
            EditorGUI.BeginChangeCheck();
            MirrorPlaneMode requestedMode = (MirrorPlaneMode)EditorGUILayout.EnumPopup(
                new GUIContent("Mirror Plane", _mirrorPlaneNormalProperty.tooltip), _mirrorPlaneMode);
            if (EditorGUI.EndChangeCheck())
            {
                _mirrorPlaneMode = requestedMode;
                if (_mirrorPlaneMode != MirrorPlaneMode.Custom)
                {
                    _mirrorPlaneNormalProperty.vector3Value = GetMirrorPlaneNormal(_mirrorPlaneMode);
                }
            }

            if (_mirrorPlaneMode == MirrorPlaneMode.Custom)
            {
                EditorGUILayout.PropertyField(_mirrorPlaneNormalProperty,
                    new GUIContent("Plane Normal", _mirrorPlaneNormalProperty.tooltip));
            }

            if (serializedObject.ApplyModifiedProperties())
            {
                Commit();
            }
        }

        private static MirrorPlaneMode GetMirrorPlaneMode(Vector3 normal)
        {
            if (normal == Vector3.right)
            {
                return MirrorPlaneMode.YZ;
            }

            if (normal == Vector3.up)
            {
                return MirrorPlaneMode.XZ;
            }

            return normal == Vector3.forward ? MirrorPlaneMode.XY : MirrorPlaneMode.Custom;
        }

        private static Vector3 GetMirrorPlaneNormal(MirrorPlaneMode mode)
        {
            return mode switch
            {
                MirrorPlaneMode.YZ => Vector3.right,
                MirrorPlaneMode.XZ => Vector3.up,
                MirrorPlaneMode.XY => Vector3.forward,
                _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, null)
            };
        }

        private SupportedHandedness GetHandedness()
        {
            if (!HasEffectiveSkeleton())
            {
                return SupportedHandedness.None;
            }

            return _handGrabPose.SupportedHands;
        }

        private void DrawHandedness(Transform trackingSpace)
        {
            EditorGUI.BeginChangeCheck();
            SupportedHandedness requestedHandedness = (SupportedHandedness)EditorGUILayout.EnumPopup(
                new GUIContent("Handedness"), GetHandedness(), IsHandednessEnabled, false);
            if (EditorGUI.EndChangeCheck()
                && TrySetHandedness(requestedHandedness, trackingSpace))
            {
                GUIUtility.ExitGUI();
            }
        }

        private bool IsHandednessEnabled(Enum handedness)
        {
            return !HasExternalHand || (SupportedHandedness)handedness != SupportedHandedness.None;
        }

        private bool TrySetHandedness(SupportedHandedness requestedHandedness, Transform trackingSpace)
        {
            SupportedHandedness currentHandedness = GetHandedness();
            if (requestedHandedness == currentHandedness || !IsHandednessEnabled(requestedHandedness))
            {
                return false;
            }

            if (HasExternalHand)
            {
                RecordUndo("Set Handedness");
                _handGrabPose.InjectSupportedHandedness(requestedHandedness);
                Commit();
                return true;
            }

            Handedness authoredHandedness = HasHandedness(requestedHandedness, Handedness.Left)
                ? Handedness.Left
                : Handedness.Right;
            if (currentHandedness == SupportedHandedness.None)
            {
                RecordUndo("Set Handedness");
                HandData initializedHand = new HandData(authoredHandedness);
                initializedHand.JointSpace = JointSpace.ParentSpace;
                FillDefaultFingers(initializedHand);
                initializedHand.SetJoint(HandJointId.HandWristRoot,
                    new HandJoint(HandJointId.HandWristRoot, WristFromTransform(trackingSpace)));
                _handGrabPose.InjectHandData(initializedHand);
                _handGrabPose.InjectSupportedHandedness(requestedHandedness);
                Commit();
                return true;
            }

            if (requestedHandedness == SupportedHandedness.None)
            {
                RecordUndo("Set Handedness");
                _handGrabPose.InjectHandData(new HandData());
                _handGrabPose.InjectSupportedHandedness(SupportedHandedness.None);
                Commit();
                return true;
            }

            HandData authoredHand = _handGrabPose.HandData;
            bool shouldMirror = requestedHandedness != SupportedHandedness.Both
                && !HasHandedness(requestedHandedness, authoredHand.Handedness);
            if (shouldMirror)
            {
                Undo.RecordObjects(new UnityEngine.Object[] { _handGrabPose, _handGrabPose.transform },
                    "Set Handedness");

                HandData mirroredHand = new HandData(authoredHandedness);
                HandDataMirroring.MirrorAcrossPlane(
                                    authoredHand, mirroredHand, _handGrabPose.MirrorPlaneNormal);
                Pose mirroredWrist = mirroredHand.GetJoint(HandJointId.HandWristRoot).Pose.Value;
                _handGrabPose.transform.SetPose(trackingSpace.TransformPose(mirroredWrist));
                _handGrabPose.InjectHandData(mirroredHand);
            }
            else
            {
                RecordUndo("Set Handedness");
            }

            _handGrabPose.InjectSupportedHandedness(requestedHandedness);
            Commit();
            return true;
        }

        private static bool HasHandedness(SupportedHandedness supportedHandedness, Handedness handedness)
        {
            return (supportedHandedness & ToSupportedHandedness(handedness)) != SupportedHandedness.None;
        }

        private static SupportedHandedness ToSupportedHandedness(Handedness handedness)
        {
            return (SupportedHandedness)(1 << (int)handedness);
        }

        private void DrawFingersFreedom()
        {
            serializedObject.Update();
            if (_fingersFreedomProperty.arraySize != Constants.NUM_FINGERS)
            {
                _fingersFreedomProperty.arraySize = Constants.NUM_FINGERS;
            }

            EditorGUILayout.LabelField("Fingers Freedom");
            using var disabledScope = new EditorGUI.DisabledScope(_editMode == CollideFingersMode);
            EditorGUI.indentLevel++;
            for (int i = 0; i < Constants.NUM_FINGERS; i++)
            {
                SerializedProperty freedom = _fingersFreedomProperty.GetArrayElementAtIndex(i);
                EditorGUI.BeginChangeCheck();
                JointFreedom displayed = _editMode == CollideFingersMode
                    ? DisplayFingerFreedom(i) : (JointFreedom)freedom.intValue;
                JointFreedom value = (JointFreedom)EditorGUILayout.EnumPopup(
                    ((HandFinger)i).ToString(), displayed);
                if (EditorGUI.EndChangeCheck())
                {
                    freedom.intValue = (int)value;
                }
            }
            EditorGUI.indentLevel--;

            if (serializedObject.ApplyModifiedProperties())
            {
                SceneView.RepaintAll();
            }
        }

        private void DrawJointRotations(HandData hand)
        {
            if (hand == null)
            {
                return;
            }
            bool readOnly = HasExternalHand || _editMode == CollideFingersMode;
            if (readOnly)
            {
                _externalRotations.CopyFrom(hand);
                _externalRotations.SetJointSpace(JointSpace.ParentSpace);
                hand = _externalRotations;
            }

            _rotationsFoldout = EditorGUILayout.Foldout(_rotationsFoldout, "Joint Rotations", true);
            if (!_rotationsFoldout)
            {
                return;
            }

            using var disabledScope = new EditorGUI.DisabledScope(readOnly);
            EditorGUI.indentLevel++;
            for (int f = 0; f < Constants.NUM_FINGERS; f++)
            {
                HandFinger finger = (HandFinger)f;
                EditorGUILayout.LabelField(finger.ToString(), EditorStyles.miniBoldLabel);
                foreach (HandJointId jointId in FingersMetadata.HAND_JOINT_IDS)
                {
                    if (HandJointUtils.JointToFingerList[(int)jointId] != finger)
                    {
                        continue;
                    }

                    HandJoint joint = hand.GetJoint(jointId);
                    if (!joint.HasPose)
                    {
                        continue;
                    }

                    Pose local = joint.Pose.Value;
                    EditorGUI.BeginChangeCheck();
                    Vector3 euler = EditorGUILayout.Vector3Field(jointId.ToString(), local.rotation.eulerAngles);
                    if (!EditorGUI.EndChangeCheck() || readOnly)
                    {
                        continue;
                    }

                    RecordUndo("Joint Rotation");
                    joint.SetPose(new Pose(local.position, Quaternion.Euler(euler)));
                    hand.SetJoint(jointId, joint);
                    Commit();
                }
            }
            EditorGUI.indentLevel--;
        }

        #endregion

        #region Scene

        private void DrawEmbeddedSurfaceSceneGUI()
        {
            SyncSurfaceRelativeTo();
            if (_embeddedSurface == null)
            {
                return;
            }

            EnsureSurfaceEditor();
            if (_surfaceEditor == null)
            {
                return;
            }

            _surfaceEditor.serializedObject.Update();
            switch (_surfaceEditor)
            {
                case SphereGrabSurfaceEditor sphereEditor:
                    sphereEditor.OnSceneGUI();
                    break;
                case CylinderGrabSurfaceEditor cylinderEditor:
                    cylinderEditor.OnSceneGUI();
                    break;
                case BoxGrabSurfaceEditor boxEditor:
                    boxEditor.OnSceneGUI();
                    break;
            }
        }

        private void GhostEditFingers(HandData hand)
        {
            if (HasExternalHand || hand == null)
            {
                return;
            }

            bool isLeft = hand.Handedness == Handedness.Left;
            Vector3 curlAxis = isLeft ? Constants.LeftThumbSide : Constants.RightThumbSide;
            Vector3 spreadAxis = isLeft ? Constants.LeftDorsal : Constants.RightDorsal;
            Transform root = _handGrabPose.transform;
            float size = GizmoScale * root.lossyScale.x;

            _fingerEditScratch.CopyFrom(hand);
            _fingerEditScratch.SetJoint(HandJointId.HandWristRoot,
                new HandJoint(HandJointId.HandWristRoot, Pose.identity));
            _fingerEditScratch.SetJointSpace(JointSpace.TrackingSpace);

            bool anyChanged = false;
            int previousFinger = -1;
            Vector3 previousPosition = default;
            for (int i = 0; i < FingersMetadata.HAND_JOINT_IDS.Length; i++)
            {
                if (!FingersMetadata.HAND_JOINT_CAN_MOVE[i])
                {
                    continue;
                }

                HandJointId jointId = FingersMetadata.HAND_JOINT_IDS[i];
                int finger = (int)HandJointUtils.JointToFingerList[(int)jointId];
                JointFreedom freedom = DisplayFingerFreedom(finger);

                HandJointId parentId = HandJointUtils.JointParentList[(int)jointId];
                ref readonly HandJoint tracked = ref _fingerEditScratch.GetJointAsReadonlyReference(jointId);
                ref readonly HandJoint parent = ref _fingerEditScratch.GetJointAsReadonlyReference(parentId);
                if (!tracked.HasPose || !parent.HasPose)
                {
                    continue;
                }

                Pose world = root.TransformPose(tracked.Pose.Value);
                if (Event.current.type == EventType.Repaint)
                {
                    Color color = FreedomColor(freedom);
                    if (previousFinger == finger)
                    {
                        Handles.color = new Color(color.r, color.g, color.b, FingerLineAlpha);
                        Handles.DrawLine(previousPosition, world.position,
                            EditorConstants.LINE_THICKNESS);
                    }

                    Handles.color = color;
                    Handles.SphereHandleCap(0, world.position, Quaternion.identity,
                        size * JointDotScale * 2f, EventType.Repaint);
                }

                previousFinger = finger;
                previousPosition = world.position;

                // Solver-driven freedom changes must not add/remove controls during a transform drag.
                if (_editMode == CollideFingersMode || freedom == JointFreedom.Free)
                {
                    continue;
                }

                EditorGUI.BeginChangeCheck();
                Handles.color = EditorConstants.PRIMARY_COLOR;
                Quaternion rotation = Handles.Disc(world.rotation, world.position,
                    world.rotation * curlAxis, size, false, 0f);
                if (FingersMetadata.HAND_JOINT_CAN_SPREAD[i])
                {
                    Handles.color = EditorConstants.SECONDARY_COLOR;
                    rotation = Handles.Disc(rotation, world.position,
                        world.rotation * spreadAxis, size, false, 0f);
                }

                if (!EditorGUI.EndChangeCheck())
                {
                    continue;
                }

                if (!anyChanged)
                {
                    RecordUndo("Bone Rotation");
                    anyChanged = true;
                }

                Quaternion parentWorld = root.TransformPose(parent.Pose.Value).rotation;
                HandJoint joint = hand.GetJoint(jointId);
                joint.SetPose(new Pose(joint.Pose.Value.position,
                    Quaternion.Inverse(parentWorld) * rotation));
                hand.SetJoint(jointId, joint);
            }

            if (anyChanged)
            {
                Commit();
            }
        }

        private static Color FreedomColor(JointFreedom freedom)
        {
            return freedom switch
            {
                JointFreedom.Free => FreeColor,
                JointFreedom.Constrained => ConstrainedColor,
                JointFreedom.Locked => LockedColor,
                _ => throw new ArgumentOutOfRangeException(nameof(freedom), freedom, null)
            };
        }

        private void GhostFollowSurface(IGrabSurface surface, Transform trackingSpace)
        {
            if (!HasEffectiveSkeleton() || _ghost == null)
            {
                return;
            }
            trackingSpace = EditorWorldSpace.Resolve(trackingSpace);
            Ray ray = HandleUtility.GUIPointToWorldRay(Event.current.mousePosition);
            PreviewHandAtSurface(_ghost, _ghostHandedness, surface, ray, trackingSpace, out Pose wrist);
            PreviewHandAtSurface(_mirroredGhost, MirroredGhostHandedness, surface, ray, trackingSpace, out _);

            Handles.color = EditorConstants.PRIMARY_COLOR;
            Handles.DrawSolidDisc(wrist.position, wrist.rotation * Vector3.right, SurfaceMarkerRadius);

            if (Event.current.type == EventType.MouseMove)
            {
                SceneView.RepaintAll();
            }
        }

        private void PreviewHandAtSurface(HandGrabPoseGhost ghost, Handedness handedness,
            IGrabSurface surface, in Ray ray, Transform trackingSpace, out Pose worldWrist)
        {
            worldWrist = Pose.identity;
            if (ghost == null)
            {
                return;
            }
            HandData preview = ghost.HandData;
            if (!_handGrabPose.TryCopyAuthoredHandData(handedness, preview, trackingSpace))
            {
                ghost.Hide();
                return;
            }

            HandJoint wrist = preview.GetJoint(HandJointId.HandWristRoot);
            worldWrist = trackingSpace.TransformPose(wrist.Pose.Value);
            IWorldReferencePoseConsumer referenceConsumer = surface as IWorldReferencePoseConsumer;
            referenceConsumer?.SetWorldReferencePose(worldWrist);
            if (surface.CalculateBestPoseAtSurface(ray, out Pose selectedWrist, trackingSpace))
            {
                worldWrist = selectedWrist;
                wrist.SetPose(trackingSpace.InverseTransformPose(selectedWrist));
                preview.SetJoint(HandJointId.HandWristRoot, wrist);
            }
            referenceConsumer?.SetWorldReferencePose(null);
            ghost.Refresh(trackingSpace);
        }

        #endregion

        #region Hand Data

        /// <summary>
        /// Returns the pose's tracking space, or an identity transform standing in for world space
        /// when none is assigned, so the hand data and surface are authored in world coordinates.
        /// </summary>
        private Transform ResolveTrackingSpace()
        {
            return EditorWorldSpace.Resolve(_handGrabPose.TrackingSpace);
        }

        /// <summary>
        /// Assigns the pose's parent as its tracking space when none is set (e.g. the offset root in
        /// Prefab Mode in Context). Like the wrist, this is derived state and not its own undo step.
        /// </summary>
        private void SyncTrackingSpace()
        {
            if (HasExternalHand)
            {
                return;
            }

            Transform parent = _handGrabPose.transform.parent;
            if (_handGrabPose.TrackingSpace != null || parent == null)
            {
                return;
            }

            _handGrabPose.InjectTrackingSpace(parent);
            Commit();
        }

        private void PrepareAuthoredHand(Transform trackingSpace)
        {
            if (HasExternalHand)
            {
                return;
            }

            HandData authoredHand = _handGrabPose.HandData;
            // Collision preview must preserve the authored joint-space representation.
            if (_editMode != CollideFingersMode)
            {
                EnsureParentSpace(authoredHand);
            }
            SyncWrist(authoredHand, trackingSpace);
        }

        private HandData GetDisplayedHand()
        {
            if (HasExternalHand)
            {
                return null;
            }

            return HasCollisionPreview ? _collisionHand.HandData : _handGrabPose.HandData;
        }

        private Pose WristFromTransform(Transform trackingSpace)
        {
            return trackingSpace.InverseTransformPose(_handGrabPose.transform.GetPose());
        }

        /// <summary>
        /// Keeps the stored wrist in step with the GameObject transform. The wrist is derived
        /// state, so this is not recorded as its own undo step: undoing a transform move re-syncs it.
        /// </summary>
        private void SyncWrist(HandData hand, Transform trackingSpace)
        {
            if (HasExternalHand || hand == null)
            {
                return;
            }

            Pose wrist = WristFromTransform(trackingSpace);
            HandJoint joint = hand.GetJoint(HandJointId.HandWristRoot);
            if (joint.HasPose && Approximately(joint.Pose.Value, wrist))
            {
                return;
            }

            JointSpace originalSpace = hand.JointSpace;
            hand.SetJointSpace(JointSpace.ParentSpace);
            joint.SetPose(wrist);
            hand.SetJoint(HandJointId.HandWristRoot, joint);
            hand.SetJointSpace(originalSpace);
            Commit();
        }

        private void EnsureParentSpace(HandData hand)
        {
            if (HasExternalHand || hand == null || hand.JointSpace == JointSpace.ParentSpace)
            {
                return;
            }

            RecordUndo("Convert Hand To Parent Space");
            hand.SetJointSpace(JointSpace.ParentSpace);
            Commit();
        }

        /// <summary>
        /// Resets every non-wrist joint to the default skeleton of the hand's handedness. The
        /// default skeleton is already parent-relative, matching <see cref="JointSpace.ParentSpace"/>.
        /// </summary>
        private static void FillDefaultFingers(HandData hand)
        {
            HandSkeleton skeleton = hand.Handedness == Handedness.Left
                ? HandSkeleton.DefaultLeftSkeleton
                : HandSkeleton.DefaultRightSkeleton;

            for (int i = (int)HandJointId.HandStart; i < (int)HandJointId.HandEnd; i++)
            {
                HandJointId jointId = (HandJointId)i;
                if (jointId == HandJointId.HandWristRoot)
                {
                    continue;
                }

                hand.SetJoint(jointId, new HandJoint(jointId, skeleton.joints[i].pose));
            }
        }

        private static bool Approximately(in Pose a, in Pose b)
        {
            return (a.position - b.position).sqrMagnitude <= PositionTolerance * PositionTolerance
                && Mathf.Abs(Quaternion.Dot(a.rotation, b.rotation)) >= 1f - RotationTolerance;
        }

        private IGrabSurface CurrentSurface()
        {
            return _surfaceProperty.objectReferenceValue as IGrabSurface;
        }

        private void RecordUndo(string label)
        {
            if (!_handlingUndoRedo)
            {
                Undo.RecordObject(_handGrabPose, label);
            }
        }

        private void Commit()
        {
            PrefabUtility.RecordPrefabInstancePropertyModifications(_handGrabPose);
            EditorUtility.SetDirty(_handGrabPose);
            if (_editMode == CollideFingersMode)
            {
                // During preview ExternalHand supplies copies, not serialized compatibility data.
                HandlePoseUpdated();
            }
            else
            {
                _handGrabPose.NotifyHandUpdated();
            }
            serializedObject.Update();
            SceneView.RepaintAll();
        }

        #endregion

        #region Ghost

        private Handedness MirroredGhostHandedness =>
                    _ghostHandedness == Handedness.Left ? Handedness.Right : Handedness.Left;

        /// <summary>
        /// Creates the authored-hand ghost and, when both hands are supported, the mirrored one.
        /// </summary>
        private void EnsureGhosts()
        {
            if (EditorUtility.IsPersistent(_handGrabPose) || !HasEffectiveSkeleton())
            {
                DestroyGhost();
                return;
            }

            bool created = false;
            Handedness handedness = _handGrabPose.HandData.Handedness;
            Transform ghostParent = HasExternalHand
                ? EditorWorldSpace.Resolve(null) : _handGrabPose.transform;
            if (_ghost == null || _ghostHandedness != handedness)
            {
                DestroyGhost();
                _ghost = new HandGrabPoseGhost(handedness, ghostParent);
                _ghostHandedness = handedness;
                created = true;
            }

            if (!_handGrabPose.TryGetAuthoredWrist(MirroredGhostHandedness, out _))
            {
                DestroyMirroredGhost();
            }
            else if (_mirroredGhost == null)
            {
                _mirroredGhost = new HandGrabPoseGhost(MirroredGhostHandedness, ghostParent);
                created = true;
            }

            if (created)
            {
                // TransformsFromHand subscribes on Start, which edit mode defers to the next tick.
                EditorApplication.QueuePlayerLoopUpdate();
            }
        }

        private void RefreshPoseGhosts(Transform trackingSpace)
        {
            RefreshPoseGhost(_ghost, _ghostHandedness, trackingSpace);
            RefreshPoseGhost(_mirroredGhost, MirroredGhostHandedness, trackingSpace);
        }

        private void RefreshPoseGhost(HandGrabPoseGhost ghost, Handedness handedness, Transform trackingSpace)
        {
            if (ghost == null)
            {
                return;
            }
            if (_handGrabPose.TryCopyAuthoredHandData(handedness, ghost.HandData, trackingSpace))
            {
                ghost.Refresh(trackingSpace);
            }
            else
            {
                ghost.Hide();
            }
        }

        private void DestroyGhost()
        {
            _ghost?.Dispose();
            _ghost = null;
            DestroyMirroredGhost();
        }

        private void DestroyMirroredGhost()
        {
            _mirroredGhost?.Dispose();
            _mirroredGhost = null;
        }

        private bool HasEffectiveSkeleton()
        {
            HandData data = _handGrabPose.HandData;
            return data != null && _handGrabPose.TryGetAuthoredWrist(data.Handedness, out _);
        }

        private void RefreshEditorPose()
        {
            RefreshExternalObservation();
            if (_handGrabPose == null || Application.isPlaying)
            {
                return;
            }

            if (_handlingUndoRedo)
            {
                return;
            }
            if (_editMode == CollideFingersMode && !HasExternalHand)
            {
                SyncTrackingSpace();
                RefreshCollisionPose();
                return;
            }

            Transform trackingSpace = ResolveTrackingSpace();
            Matrix4x4 poseTransformMatrix = _handGrabPose.transform.localToWorldMatrix;
            Matrix4x4 trackingSpaceMatrix = trackingSpace.localToWorldMatrix;
            if (_poseTransformMatrix == poseTransformMatrix && _trackingSpaceMatrix == trackingSpaceMatrix)
            {
                return;
            }

            _poseTransformMatrix = poseTransformMatrix;
            _trackingSpaceMatrix = trackingSpaceMatrix;
            if (HasExternalHand)
            {
                _handGrabPose.NotifyHandUpdated();
            }
            else if (HasEffectiveSkeleton())
            {
                PrepareAuthoredHand(trackingSpace);
                HandlePoseUpdated();
            }
        }

        private void RefreshExternalObservation()
        {
            if (_handGrabPose == null)
            {
                CleanupExternalObservation();
                return;
            }

            serializedObject.Update();
            UnityEngine.Object reference = serializedObject.FindProperty(HandSourceField).objectReferenceValue;
            if (!Application.isPlaying
                && !ReferenceEquals(reference, _handGrabPose.ExternalHand as UnityEngine.Object))
            {
                _handGrabPose.InjectOptionalExternalHand(reference as IHand);
            }
            IHand source = _handGrabPose.ExternalHand;
            if (ReferenceEquals(source, _collisionHand))
            {
                source = null;
            }
            if (source != null && _collisionHand != null)
            {
                EndCollisionSession(false);
            }
            bool playing = Application.isPlaying;
            if (ReferenceEquals(source, _observedExternalHand)
                && (source == null || playing == _observingInPlayMode))
            {
                _observingInPlayMode = playing;
                return;
            }

            UnsubscribeExternalHand();
            _observedExternalHand = source;
            _observingInPlayMode = playing;
            if (!playing && source != null)
            {
                _subscribedExternalHand = source;
                source.WhenHandUpdated += HandleExternalHandUpdated;
            }
            DestroyGhost();
            if (!playing)
            {
                _handGrabPose.NotifyHandUpdated();
                RefreshPoseGhosts(ResolveTrackingSpace());
            }
            Repaint();
            SceneView.RepaintAll();
        }

        private void HandleExternalHandUpdated()
        {
            if (!Application.isPlaying && _handGrabPose != null
                && ReferenceEquals(_subscribedExternalHand, _handGrabPose.ExternalHand))
            {
                _handGrabPose.NotifyHandUpdated();
            }
        }

        private void HandlePoseUpdated()
        {
            EnsureGhosts();
            if (_editMode != FollowSurfaceMode)
            {
                RefreshPoseGhosts(ResolveTrackingSpace());
            }
            SyncSurfaceRelativeTo();
            Repaint();
            SceneView.RepaintAll();
        }

        private void UnsubscribeExternalHand()
        {
            if (_subscribedExternalHand != null)
            {
                _subscribedExternalHand.WhenHandUpdated -= HandleExternalHandUpdated;
                _subscribedExternalHand = null;
            }
        }

        private void CleanupExternalObservation()
        {
            EditorApplication.update -= RefreshEditorPose;
            AssemblyReloadEvents.beforeAssemblyReload -= CleanupExternalObservation;
            EditorApplication.playModeStateChanged -= HandlePlayModeStateChanged;
            EndCollisionSession();
            DestroyGhost();
            if (_handGrabPose != null)
            {
                _handGrabPose.WhenHandUpdated -= HandlePoseUpdated;
            }
            UnsubscribeExternalHand();
            _observedExternalHand = null;
        }

        private void HandleUndoRedo()
        {
            if (_handGrabPose == null)
            {
                return;
            }

            _handlingUndoRedo = true;
            try
            {
                IHand previousSource = _observedExternalHand;
                RefreshExternalObservation();
                serializedObject.Update();
                _pendingCustomSurface = false;
                if (!HasExternalHand && HasEffectiveSkeleton())
                {
                    // Wrist placement is derived; recorded finger rotations/freedoms are authoritative.
                    SyncWrist(_handGrabPose.HandData, ResolveTrackingSpace());
                }
                if (_collisionHand == null
                    && (ReferenceEquals(previousSource, _observedExternalHand) || Application.isPlaying))
                {
                    _handGrabPose.NotifyHandUpdated();
                }
                SyncSurfaceRelativeTo();
                _mirrorPlaneMode = GetMirrorPlaneMode(_mirrorPlaneNormalProperty.vector3Value);
                _poseTransformMatrix = _handGrabPose.transform.localToWorldMatrix;
                _trackingSpaceMatrix = ResolveTrackingSpace().localToWorldMatrix;
                if (_editMode == CollideFingersMode)
                {
                    RefreshCollisionPose(force: true);
                }
            }
            finally
            {
                _handlingUndoRedo = false;
            }
            Repaint();
            SceneView.RepaintAll();
        }

        #endregion
    }
}
