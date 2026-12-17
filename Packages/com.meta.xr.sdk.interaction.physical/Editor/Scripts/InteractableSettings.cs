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

using Meta.XR.Interaction.Grab;
using Meta.XR.Interaction.Grab.Editor;
using Meta.XR.Interaction.Input;
using Meta.XR.Interaction.Pointing;
using Oculus.Interaction;
using Oculus.Interaction.Surfaces;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.SceneManagement;
using Handedness = Oculus.Interaction.Input.Handedness;
using HandJoint = Meta.XR.Interaction.Input.HandJoint;
using HandJointId = Oculus.Interaction.Input.HandJointId;
using Object = UnityEngine.Object;

namespace Meta.XR.Interaction.Editor
{
    internal sealed class InteractableSettings : IDisposable
    {
        private const string IconsPath = "Packages/com.meta.xr.sdk.interaction.physical/Editor/Icons/";
        private const string MovementTargetProperty = "_targetTransform";
        private const float ColliderButtonWidth = 22f;
        private const float ColliderArrowWidth = 15f;
        private const float ColliderRowGap = 4f;

        private static readonly HashSet<string> AutoWiredFields = new()
        {
            "m_Script", "_interactable", "_surfacePatch", "_surface",
        };

        private static readonly Dictionary<Type, (string Tooltip, string Hint)> ComponentGuidance = new()
        {
            [typeof(GrabbingRuleProvider)] = (
                "Choose which pinch and palm grabs this object accepts.",
                "Set whether users can grab this object with a pinch, a palm grip, or both. For example, a zipper pull " +
                "might require a pinch, while a suitcase handle might require a palm grip. You can also choose which " +
                "fingers must engage."),
            [typeof(HandGrabPoseGroup)] = (
                "Choose from authored hand poses when a user grabs this object.",
                "Assign poses for the different places users can hold this object, such as a mug's handle or body. " +
                "The group picks the pose that best fits each grab."),
            [typeof(HandGrabVisualAlignmentProvider)] = (
                "Control when the displayed hand aligns to the grab pose.",
                "Choose whether the displayed hand aligns when the user grabs or starts moving toward the pose " +
                "while hovering. Use hover alignment to preview the grip as the hand approaches."),
            [typeof(InteractableMovementProvider)] = (
                "Override how this object moves when grabbed.",
                "The first movement override whose filter matches the interactor controls how the object moves."),
            [typeof(PokeSetup)] = (
                "Tune how a fingertip hovers and presses on this UI panel.",
                "Use the distance settings to tune how close a fingertip " +
                "must be to hover and how far it can slide before a press cancels."),
        };

        private readonly HashSet<InteractionModality> _expandedCategories = new();
        private readonly HashSet<(GameObject Source, bool Linked)> _expandedColliderGroups = new();
        private readonly Dictionary<string, bool> _foldouts = new();
        // Kept alive between draws: a UnityEvent's function menu writes through the drawn
        // SerializedObject after OnInspectorGUI has returned.
        private readonly Dictionary<Component, SerializedObject> _serializedObjects = new();
        private bool _pointingEventsExpanded;
        private Interactable _colliderDropTarget;
        private Texture2D _customizeIcon;
        private Texture2D _wrenchIcon;

        internal InterfaceReferenceFields InterfaceFields { get; } = new();

        internal void DrawSetupReferences(Interactable interactable, InteractionModality category,
            IReadOnlyList<Collider> linkedColliders, IEnumerable<(PointingMethods Methods, Component Element)> canvasElements)
        {
            bool isGrab = category == InteractionModality.Grab;
            var grabbable = isGrab ? SimplifiedSetup.GetElement(interactable, category) as Grabbable : null;
            var canvases = Array.Empty<(Object Target, PointingMethods Methods)>();
            var surfaces = Array.Empty<(Object Target, PointingMethods Methods)>();
            if (!isGrab)
            {
                PointingMethods selected = SimplifiedSetup.GetPointingSelection(interactable, category);
                if (category == InteractionModality.CanvasRay)
                {
                    var assigned = canvasElements.Select(connection => (
                            Target: (Object)SimplifiedSetup.GetPointingTargetCanvas(connection.Element), connection.Methods))
                        .Where(reference => reference.Target != null).ToArray();
                    PointingMethods assignedMethods = assigned.Aggregate(PointingMethods.None,
                        (methods, reference) => methods | reference.Methods);
                    canvases = GroupPointingReferences(assigned.Append((null, selected & ~assignedMethods)));
                }
                surfaces = GroupPointingReferences(new[]
                {
                    (SimplifiedSetup.GetSurfacePatch(interactable) as Object, selected & PointingMethods.Poke),
                    (SimplifiedSetup.GetPointingSurface(interactable), selected & PointingMethods.RayAndGaze),
                });
            }
            EditorGUILayout.Space(6f);
            using var section = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
            EditorGUILayout.LabelField("Detection Colliders", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("Hands and controllers find this object through these colliders. " +
                "Link at least one so it can be interacted with.", EditorStyles.wordWrappedMiniLabel);
            DrawLinkedColliders(interactable, linkedColliders);

            if (grabbable == null && canvases.Length == 0 && surfaces.Length == 0)
            {
                return;
            }
            EditorGUILayout.Space(6f);
            EditorGUILayout.LabelField("Setup References", EditorStyles.boldLabel);
            if (grabbable != null)
            {
                DrawGrabTarget(grabbable);
            }
            DrawCanvasReferences(interactable, canvases);
            if (category == InteractionModality.Ray && surfaces.Length > 0)
            {
                EditorGUILayout.LabelField("Optional. Without a surface, pointing hits the detection colliders.",
                    EditorStyles.wordWrappedMiniLabel);
            }
            foreach (var (target, methods) in surfaces)
            {
                string title = surfaces.Length == 1 ? "Surface" : $"{PointingMethodsLabel(methods)} Surface";
                InterfaceFields.Draw($"Surface:{methods}", new GUIContent(title, "The surface used for pointing hits."),
                    methods.HasFlag(PointingMethods.Poke) ? typeof(ISurfacePatch) : typeof(ISurface), target,
                    surface => AssignSurface(interactable, surface, methods));
            }
        }

        private static void DrawGrabTarget(Grabbable grabbable)
        {
            using var serialized = new SerializedObject(grabbable);
            SerializedProperty target = serialized.FindProperty(MovementTargetProperty);
            var assignedTarget = target.objectReferenceValue as Transform;
            GameObject currentTarget = assignedTarget != null ? assignedTarget.gameObject : grabbable.gameObject;
            Rect row = EditorGUILayout.GetControlRect();
            var label = new GUIContent("Grab Target", "The object that moves when you grab this Interactable.");
            label = EditorGUI.BeginProperty(row, label, target);
            EditorGUI.BeginChangeCheck();
            var replacement = EditorGUI.ObjectField(row, label, currentTarget, typeof(GameObject),
                allowSceneObjects: !EditorUtility.IsPersistent(grabbable)) as GameObject;
            bool changed = EditorGUI.EndChangeCheck();
            EditorGUI.EndProperty();
            if (!changed || replacement == currentTarget)
            {
                return;
            }

            target.objectReferenceValue = replacement != null && replacement != grabbable.gameObject
                ? replacement.transform : null;
            if (serialized.ApplyModifiedProperties() && replacement != null)
            {
                EditorGUIUtility.PingObject(replacement);
            }
        }

        private static (Object Target, PointingMethods Methods)[] GroupPointingReferences(
            IEnumerable<(Object Target, PointingMethods Methods)> references) =>
            references.Where(reference => reference.Methods != PointingMethods.None)
                .GroupBy(reference => reference.Target != null ? reference.Target : null)
                .Select(group => (group.Key,
                    group.Aggregate(PointingMethods.None, (methods, reference) => methods | reference.Methods)))
                .ToArray();

        private static void DrawCanvasReferences(Interactable interactable,
            IReadOnlyList<(Object Target, PointingMethods Methods)> references)
        {
            foreach (var (target, methods) in references)
            {
                string title = references.Count == 1 ? "Target Canvas" : $"{PointingMethodsLabel(methods)} Target Canvas";
                var replacement = EditorGUILayout.ObjectField(new GUIContent(title, "The Canvas that receives pointing input."),
                    target, typeof(Canvas), true) as Canvas;
                if (replacement != null && replacement != target)
                {
                    AssignCanvas(interactable, (Canvas)target, replacement, methods);
                }
            }
        }

        internal static bool IsSceneReference(Interactable interactable, Component component) =>
            component != null && component.gameObject.activeInHierarchy &&
            component.gameObject.scene == interactable.gameObject.scene;

        /// <summary>
        /// Whether <paramref name="canvas"/> can receive pointing for <paramref name="interactable"/>; logs why not.
        /// </summary>
        internal static bool IsAssignableCanvas(Interactable interactable, Canvas canvas, bool requireWorldSpace)
        {
            if (IsSceneReference(interactable, canvas) && canvas.enabled &&
                (!requireWorldSpace || canvas.renderMode == RenderMode.WorldSpace))
            {
                return true;
            }
            Debug.LogWarning(requireWorldSpace ? "Choose an active World Space Canvas in the same scene."
                : "Choose an active Canvas in the same scene.", canvas);
            return false;
        }

        private static void AssignCanvas(Interactable interactable, Canvas previous, Canvas replacement, PointingMethods methods)
        {
            if (!IsAssignableCanvas(interactable, replacement, requireWorldSpace: false))
            {
                return;
            }
            InteractableEditor.ApplySetupFixes(interactable, "Assign Target Canvas", new Func<GameObject>[]
            {
                () => SimplifiedSetup.ReplacePointingCanvas(interactable, previous, replacement, methods),
            });
        }

        /// <summary>
        /// Resolves <paramref name="dropped"/> to a surface usable for <paramref name="methods"/>, or logs why not.
        /// </summary>
        internal static bool TryResolveSurface(Interactable interactable, Object dropped, PointingMethods methods,
            out Object surface)
        {
            bool poke = methods.HasFlag(PointingMethods.Poke);
            surface = poke ? SimplifiedSetup.ResolveSurface(dropped) : SimplifiedSetup.ResolvePointingSurface(dropped);
            if (surface is Component component && IsSceneReference(interactable, component) &&
                (!poke || SimplifiedSetup.IsUsablePointingPatch(surface)))
            {
                return true;
            }
            Debug.LogWarning(poke ? "Choose an active surface patch in the same scene."
                : "Choose an active hit-test surface in the same scene.", dropped);
            return false;
        }

        /// <param name="replacement">The new surface, or null to clear it.</param>
        internal static void AssignSurface(Interactable interactable, Object replacement, PointingMethods methods)
        {
            if (replacement == null)
            {
                InteractableEditor.ApplySetupFixes(interactable, "Clear Pointing Surface",
                    () => SimplifiedSetup.ClearPointingSurface(interactable, methods));
                return;
            }
            if (TryResolveSurface(interactable, replacement, methods, out Object surface))
            {
                InteractableEditor.ApplySetupFixes(interactable, "Assign Pointing Surface", new Func<GameObject>[]
                {
                    () => SimplifiedSetup.ReplacePointingSurface(interactable, surface, methods),
                });
            }
        }

        private static string PointingMethodsLabel(PointingMethods methods) => methods switch
        {
            PointingMethods.Poke => "Poke",
            PointingMethods.Ray => "Ray",
            PointingMethods.Gaze => "Gaze",
            PointingMethods.Poke | PointingMethods.Ray => "Poke and Ray",
            PointingMethods.Poke | PointingMethods.Gaze => "Poke and Gaze",
            PointingMethods.RayAndGaze => "Ray and Gaze",
            PointingMethods.All => "Poke, Ray, and Gaze",
            _ => methods.ToString(),
        };

        private void DrawLinkedColliders(Interactable interactable, IReadOnlyList<Collider> colliders)
        {
            var groups = SimplifiedSetup.GetLinkedColliderSources(interactable).Select(source => (Source: source, Linked: true))
                .Concat(SimplifiedSetup.FindUnlinkedColliderSources(interactable, colliders).Select(source => (Source: source, Linked: false)))
                .Select(entry =>
                {
                    var groupColliders = new List<Collider>();
                    Rigidbody body = InteractableEditor.GetLinkGroup(entry.Source, groupColliders);
                    return (entry.Source, Body: body, Colliders: groupColliders, entry.Linked);
                })
                .Append(default)
                .ToArray();
            _expandedColliderGroups.IntersectWith(groups.Select(group => (group.Source, group.Linked)));
            float lineHeight = EditorGUIUtility.singleLineHeight + 2f;
            var list = new ReorderableList(groups, groups.GetType().GetElementType(), false, false, false, false)
            {
                headerHeight = 0f,
                footerHeight = 0f,
                showDefaultBackground = false,
                onCanRemoveCallback = _ => false,
                elementHeightCallback = index =>
                {
                    var group = groups[index];
                    if (group.Source == null)
                    {
                        return lineHeight;
                    }
                    bool expandable = group.Body != null || group.Colliders.Count > 1;
                    return lineHeight * (expandable && _expandedColliderGroups.Contains((group.Source, group.Linked))
                        ? 1 + Mathf.Max(1, group.Colliders.Count) : 1);
                },
                drawElementCallback = (rect, index, active, focused) =>
                {
                    var group = groups[index];
                    if (group.Source == null)
                    {
                        DrawAddColliderRow(rect, interactable, colliders);
                    }
                    else
                    {
                        DrawColliderGroup(rect, interactable, group.Source, group.Body, group.Colliders, group.Linked);
                    }
                },
            };
            list.DoLayoutList();
        }

        private void DrawColliderGroup(Rect rect, Interactable interactable, GameObject source, Rigidbody body,
            List<Collider> colliders, bool linked)
        {
            float lineHeight = EditorGUIUtility.singleLineHeight;
            rect.y += 1f;
            rect.height = lineHeight;
            var button = new Rect(rect.x, rect.y, ColliderButtonWidth, lineHeight);
            Rect label = ColliderRowLabel(rect);
            bool expandable = body != null || colliders.Count > 1;
            var group = (source, linked);
            bool expanded = expandable && _expandedColliderGroups.Contains(group);
            var arrow = new Rect(label.x - ColliderArrowWidth, rect.y, ColliderArrowWidth, lineHeight);
            if (expandable && GUI.Toggle(arrow, expanded, GUIContent.none, EditorStyles.foldout) != expanded)
            {
                if (expanded)
                {
                    _expandedColliderGroups.Remove(group);
                }
                else
                {
                    _expandedColliderGroups.Add(group);
                }
                GUIUtility.ExitGUI();
            }

            if (GUI.Button(label, InteractableEditor.GetLinkGroupLabel(source, body, colliders), EditorStyles.label))
            {
                EditorGUIUtility.PingObject(source);
            }

            bool automatic = linked && source == interactable.gameObject;
            string tooltip = linked
                ? "Unlink this GameObject and the colliders it links to this Interactable."
                : "Link this GameObject and its collider group to this Interactable.";
            if (automatic)
            {
                tooltip = body != null
                    ? "This Rigidbody cannot be unlinked because it is on the same GameObject as the Interactable. Move a collider outside this Rigidbody's hierarchy to unlink it."
                    : "This collider cannot be unlinked because it is on the same GameObject as the Interactable. Move it to a different GameObject to unlink it.";
            }
            using (new EditorGUI.DisabledScope(automatic))
            {
                if (InteractableEditor.DrawColliderLinkButton(button, linked, tooltip))
                {
                    _expandedColliderGroups.Remove(group);
                    if (linked)
                    {
                        InteractableEditor.ApplySetupFixes(interactable, "Unlink from Interactable",
                            () => SimplifiedSetup.RemoveColliderLink(source, interactable));
                    }
                    else
                    {
                        LinkColliderSources(interactable, new[] { source });
                    }
                }
            }

            if (expanded)
            {
                label.xMin += ColliderArrowWidth;
                if (colliders.Count == 0)
                {
                    label.y += lineHeight + 2f;
                    EditorGUI.LabelField(label, "No attached colliders", EditorStyles.miniLabel);
                }
                foreach (Collider collider in colliders)
                {
                    label.y += lineHeight + 2f;
                    if (GUI.Button(label, $"{collider.GetType().Name} on '{collider.gameObject.name}'", EditorStyles.miniLabel))
                    {
                        EditorGUIUtility.PingObject(collider.gameObject);
                    }
                }
            }
        }

        private static Rect ColliderRowLabel(Rect rect)
        {
            rect.xMin += ColliderButtonWidth + ColliderRowGap + ColliderArrowWidth;
            return rect;
        }

        private void DrawAddColliderRow(Rect rect, Interactable interactable, IReadOnlyList<Collider> linked)
        {
            rect.y += 1f;
            rect.height = EditorGUIUtility.singleLineHeight;
            var button = new Rect(rect.x, rect.y, ColliderButtonWidth, rect.height);
            Rect label = ColliderRowLabel(rect);
            if (_colliderDropTarget == interactable)
            {
                if (GUI.Button(button, new GUIContent("×", "Close the empty collider slot."), EditorStyles.miniButton))
                {
                    _colliderDropTarget = null;
                    GUIUtility.ExitGUI();
                }
                Event current = Event.current;
                if (current.type is EventType.DragUpdated or EventType.DragPerform)
                {
                    Object[] dragged = DragAndDrop.objectReferences;
                    if (dragged.Length > 1 ||
                        (dragged.Length == 1 && dragged[0] is GameObject source &&
                            !source.TryGetComponent(out Collider _) && source.TryGetComponent(out Rigidbody _)))
                    {
                        HandleColliderDrop(label, interactable, linked);
                    }
                }

                var collider = EditorGUI.ObjectField(label, null, typeof(Collider), true) as Collider;
                if (collider != null)
                {
                    GameObject[] sources = AdditionalColliderSources(interactable, linked, new[] { collider });
                    if (sources.Length > 0)
                    {
                        _colliderDropTarget = null;
                        LinkColliderSources(interactable, sources);
                    }
                    else
                    {
                        Debug.LogWarning("Choose an enabled collider in the same scene that is not already linked.", collider);
                    }
                }
                return;
            }

            const string tooltip = "Open a slot to add colliders from the Hierarchy.";
            bool clickedIcon = GUI.Button(button, new GUIContent("+", tooltip), EditorStyles.miniButton);
            if (GUI.Button(label, new GUIContent("Add Collider", tooltip), EditorStyles.label) || clickedIcon)
            {
                _colliderDropTarget = interactable;
                GUIUtility.ExitGUI();
            }

            HandleColliderDrop(rect, interactable, linked);
        }

        private void HandleColliderDrop(Rect rect, Interactable interactable, IReadOnlyList<Collider> linked)
        {
            Event current = Event.current;
            if (!rect.Contains(current.mousePosition) || current.type is not (EventType.DragUpdated or EventType.DragPerform))
            {
                return;
            }
            GameObject[] sources = AdditionalColliderSources(interactable, linked,
                DragAndDrop.objectReferences.SelectMany(DroppedColliders));
            DragAndDrop.visualMode = sources.Length > 0 ? DragAndDropVisualMode.Link : DragAndDropVisualMode.Rejected;
            bool perform = current.type == EventType.DragPerform && sources.Length > 0;
            current.Use();
            if (perform)
            {
                DragAndDrop.AcceptDrag();
                _colliderDropTarget = null;
                LinkColliderSources(interactable, sources);
            }
        }

        private static IEnumerable<Collider> DroppedColliders(Object dropped)
        {
            if (dropped is Collider collider)
            {
                return new[] { collider };
            }
            var colliders = new List<Collider>();
            if (dropped is GameObject source)
            {
                InteractableEditor.GetLinkGroup(source, colliders);
            }
            return colliders;
        }

        private static GameObject[] AdditionalColliderSources(Interactable interactable, IReadOnlyList<Collider> linked,
            IEnumerable<Collider> candidates) => candidates
            .Where(collider => IsSceneReference(interactable, collider) && collider.enabled && !linked.Contains(collider))
            .Select(SimplifiedSetup.GetColliderLinkSource).Distinct().ToArray();

        private static void LinkColliderSources(Interactable interactable, GameObject[] sources)
        {
            if (sources.Length > 0)
            {
                InteractableEditor.ApplySetupFixes(interactable, "Link Colliders", new Func<GameObject>[]
                {
                    () => InteractableEditor.LinkColliders(interactable, sources),
                });
            }
        }

        public void Draw(Interactable interactable, InteractionModality category)
        {
            IReadOnlyList<Type> types = category == InteractionModality.CanvasRay &&
                SimplifiedSetup.HasSetup(interactable, InteractionModality.Poke) && SimplifiedSetup.HasPokeCanvas(interactable)
                ? SimplifiedSetup.GetComponentTypes(InteractionModality.Poke) : SimplifiedSetup.GetComponentTypes(category);
            if (types.Count == 0)
            {
                return;
            }

            if (_customizeIcon == null || _wrenchIcon == null)
            {
                _customizeIcon = AssetDatabase.LoadAssetAtPath<Texture2D>(IconsPath + "ovr_icon_utilities.png");
                _wrenchIcon = AssetDatabase.LoadAssetAtPath<Texture2D>(IconsPath + "ovr_icon_prototype.png");
            }

            EditorGUILayout.Space();
            using var section = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
            if (!DrawCustomizationFoldout(category))
            {
                return;
            }

            DrawResetAll(interactable, category, types);
            Component pendingRemoval = DrawComponentOptions(interactable, types);
            if (pendingRemoval != null)
            {
                InteractableEditor.ApplySetupFixes(interactable,
                    $"Remove {ObjectNames.NicifyVariableName(pendingRemoval.GetType().Name)}",
                    () => Undo.DestroyObjectImmediate(pendingRemoval));
            }
        }

        public void DrawPointingActions(Interactable interactable)
        {
            var bindings = SimplifiedSetup.Get3DPointingEvents(interactable)
                .Where(binding => binding.Wrapper != null).ToArray();
            if (bindings.Length == 0)
            {
                return;
            }

            EditorGUILayout.Space(6f);
            using var section = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
            EditorGUILayout.LabelField("Interaction Actions", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("Use these events to run actions when someone points at or selects this 3D object.",
                EditorStyles.wordWrappedMiniLabel);

            bool expanded = InteractableEditor.DrawFoldoutHeader(_pointingEventsExpanded, "Events");
            if (expanded != _pointingEventsExpanded)
            {
                _pointingEventsExpanded = expanded;
                GUIUtility.ExitGUI();
            }
            if (!expanded)
            {
                return;
            }

            using var indent = new EditorGUI.IndentLevelScope();
            foreach (var (receiver, wrapper) in bindings)
            {
                if (bindings.Length > 1)
                {
                    EditorGUILayout.LabelField(receiver.name, EditorStyles.boldLabel);
                }
                DrawNormalFields(wrapper);
            }
        }

        private bool DrawCustomizationFoldout(InteractionModality category)
        {
            bool expanded = _expandedCategories.Contains(category);
            using var header = new EditorGUILayout.HorizontalScope();
            bool next = InteractableEditor.DrawFoldoutHeader(expanded,
                $"Customize your {InteractableEditor.CategoryLabel(category)}", useLargeTitle: true);
            Rect icon = GUILayoutUtility.GetRect(20f, EditorGUIUtility.singleLineHeight, GUILayout.Width(20f));
            DrawIcon(icon, _customizeIcon, EditorStyles.largeLabel.normal.textColor);

            if (next != expanded)
            {
                if (next)
                {
                    _expandedCategories.Add(category);
                }
                else
                {
                    _expandedCategories.Remove(category);
                }
                GUIUtility.ExitGUI();
            }
            return expanded;
        }

        private static void DrawResetAll(Interactable interactable, InteractionModality category, IEnumerable<Type> types)
        {
            Component[] tuning = types
                .Where(type => type == typeof(PokeSetup) || type == typeof(GrabbingRuleProvider) ||
                    type == typeof(HandGrabVisualAlignmentProvider))
                .Select(type => interactable.GetComponent(type))
                .Where(component => component != null)
                .ToArray();
            if (tuning.Length == 0)
            {
                return;
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.FlexibleSpace();
                if (!GUILayout.Button(new GUIContent("Reset All",
                    "Restore the default tuning values. Keep the assigned components and references."),
                    GUILayout.ExpandWidth(false)))
                {
                    return;
                }
            }

            InteractableEditor.ApplySetupFixes(interactable, $"Reset {InteractableEditor.CategoryLabel(category)} Settings",
                () => ResetTuning(tuning));
        }

        private static void ResetTuning(Component[] tuning)
        {
            var scratch = new GameObject { hideFlags = HideFlags.HideAndDontSave };
            scratch.SetActive(false);
            try
            {
                foreach (Component component in tuning)
                {
                    Component defaults = scratch.AddComponent(component.GetType());
                    using var source = new SerializedObject(defaults);
                    using var destination = new SerializedObject(component);
                    using SerializedProperty property = source.GetIterator();
                    bool enterChildren = true;
                    while (property.NextVisible(enterChildren))
                    {
                        enterChildren = false;
                        if (!AutoWiredFields.Contains(property.name))
                        {
                            destination.CopyFromSerializedProperty(property);
                        }
                    }
                    destination.ApplyModifiedProperties();
                }
            }
            finally
            {
                Object.DestroyImmediate(scratch);
            }
        }

        private Component DrawComponentOptions(Interactable interactable, IEnumerable<Type> types)
        {
            Component pendingRemoval = null;
            foreach (Type type in types)
            {
                string name = ObjectNames.NicifyVariableName(type.Name);
                var guidance = ComponentGuidance[type];
                Component component = interactable.GetComponent(type);
                EditorGUILayout.Space(4f);
                if (component != null)
                {
                    pendingRemoval = DrawInstalledComponent(component, name, guidance.Hint) ?? pendingRemoval;
                    continue;
                }

                if (DrawAddRow(name, guidance.Hint, guidance.Tooltip))
                {
                    if (type == typeof(HandGrabPoseGroup))
                    {
                        InteractableEditor.ApplySetupFixes(interactable, "Add Hand Grab Pose Group",
                            new Func<GameObject>[] { () => AddHandGrabPoseGroup(interactable) });
                        return pendingRemoval;
                    }
                    InteractableEditor.ApplySetupFixes(interactable, $"Add {name}",
                        () => Undo.AddComponent(interactable.gameObject, type));
                }
            }
            return pendingRemoval;
        }

        private static GameObject AddHandGrabPoseGroup(Interactable interactable)
        {
            const string undoName = "Add Hand Grab Pose Group";
            GameObject owner = interactable.gameObject;
            if (EditorUtility.IsPersistent(owner) || !owner.scene.isLoaded)
            {
                Debug.LogWarning("Open the prefab in Prefab Mode to add a Hand Grab Pose Group.", owner);
                return null;
            }

            var group = Undo.AddComponent<HandGrabPoseGroup>(owner);
            string name = GameObjectUtility.GetUniqueNameForSibling(owner.transform, "Hand Grab Pose");
            var poseObject = new GameObject(name);
            if (poseObject.scene != owner.scene)
            {
                SceneManager.MoveGameObjectToScene(poseObject, owner.scene);
            }
            Undo.RegisterCreatedObjectUndo(poseObject, undoName);
            Undo.SetTransformParent(poseObject.transform, owner.transform, undoName);
            Undo.RecordObject(poseObject.transform, undoName);
            poseObject.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            poseObject.transform.localScale = Vector3.one;

            var pose = Undo.AddComponent<HandGrabPose>(poseObject);
            var hand = new HandData(Handedness.Left);
            hand.SetJointSpace(JointSpace.ParentSpace);
            ScaleInterpolatedHandGrabPoseAuthoring.FillDefaultFingers(hand);
            hand.SetJoint(HandJointId.HandWristRoot, new HandJoint(HandJointId.HandWristRoot, Pose.identity));

            Undo.RecordObject(pose, undoName);
            pose.InjectAllHandGrabPose(owner.transform, hand);
            PrefabUtility.RecordPrefabInstancePropertyModifications(pose);

            using var serializedGroup = new SerializedObject(group);
            SerializedProperty poses = serializedGroup.FindProperty("_handGrabPoses");
            poses.arraySize = 1;
            poses.GetArrayElementAtIndex(0).objectReferenceValue = pose;
            serializedGroup.ApplyModifiedProperties();
            return poseObject;
        }

        private bool DrawAddRow(string name, string description, string tooltip)
        {
            using var row = new EditorGUILayout.HorizontalScope();
            Rect wrench = GUILayoutUtility.GetRect(16f, EditorGUIUtility.singleLineHeight, GUILayout.Width(16f));
            DrawIcon(wrench, _wrenchIcon, EditorStyles.linkLabel.normal.textColor);
            using (new EditorGUILayout.VerticalScope())
            {
                EditorGUILayout.LabelField(new GUIContent(name, tooltip), EditorStyles.linkLabel);
                EditorGUILayout.LabelField(description, EditorStyles.wordWrappedMiniLabel);
            }

            using var buttons = new EditorGUILayout.VerticalScope(GUILayout.ExpandWidth(false));
            return DrawAddButton("Add", tooltip);
        }

        private static bool DrawAddButton(string text, string tooltip) =>
            GUILayout.Button(new GUIContent($"+ {text}", tooltip), EditorStyles.miniButton,
                GUILayout.MinWidth(64f), GUILayout.Height(22f), GUILayout.ExpandWidth(false));

        private static void DrawIcon(Rect rect, Texture2D icon, Color tint)
        {
            if (icon != null && Event.current.type == EventType.Repaint)
            {
                GUI.DrawTexture(rect, icon, ScaleMode.ScaleToFit, true, 0f, tint, 0f, 0f);
            }
        }

        private Component DrawInstalledComponent(Component component, string name, string hint)
        {
            string key = component.GetType().FullName;
            bool wasExpanded = !_foldouts.TryGetValue(key, out bool saved) || saved;
            bool expanded;
            bool remove;

            using var section = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
            using (new EditorGUILayout.HorizontalScope())
            {
                expanded = InteractableEditor.DrawFoldoutHeader(wasExpanded, name);
                remove = GUILayout.Button(new GUIContent("Remove", $"Remove the {name} component."),
                    EditorStyles.miniButton, GUILayout.Width(60f));
            }

            if (expanded != wasExpanded)
            {
                _foldouts[key] = expanded;
                GUIUtility.ExitGUI();
            }

            if (expanded)
            {
                if (!string.IsNullOrEmpty(hint))
                {
                    EditorGUILayout.HelpBox(hint, MessageType.Info);
                }
                using var indent = new EditorGUI.IndentLevelScope();
                DrawNormalFields(component);
            }
            return remove ? component : null;
        }

        public void Dispose()
        {
            foreach (SerializedObject so in _serializedObjects.Values)
            {
                so.Dispose();
            }
            _serializedObjects.Clear();
            InterfaceFields.Dispose();
        }

        private SerializedObject GetSerializedObject(Component component)
        {
            if (!_serializedObjects.TryGetValue(component, out SerializedObject so) || so.targetObject == null)
            {
                so?.Dispose();
                so = new SerializedObject(component);
                _serializedObjects[component] = so;
            }
            return so;
        }

        private void DrawNormalFields(Component component)
        {
            SerializedObject so = GetSerializedObject(component);
            so.Update();
            SerializedProperty property = so.GetIterator();
            bool enterChildren = true;
            bool any = false;
            while (property.NextVisible(enterChildren))
            {
                enterChildren = false;
                if (AutoWiredFields.Contains(property.name) ||
                    (component is PointableUnityEventWrapper && property.name == "_pointable"))
                {
                    continue;
                }
                EditorGUILayout.PropertyField(property, true);
                any = true;
            }
            if (!any)
            {
                EditorGUILayout.LabelField("Nothing to set here. See the regular Unity Inspector.", EditorStyles.miniLabel);
            }
            so.ApplyModifiedProperties();
        }

    }
}
