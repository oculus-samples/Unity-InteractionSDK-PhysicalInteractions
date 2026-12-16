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
using Meta.XR.Interaction.Detectors;
using Meta.XR.Interaction.Grab;
using Meta.XR.Interaction.Pointing;
using Oculus.Interaction;
using Oculus.Interaction.Surfaces;
using Oculus.Interaction.UnityCanvas;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Meta.XR.Interaction.Editor
{
    internal enum SetupValidationGroup
    {
        Shared,
        NearGrab,
        DistanceGrab,
        GazeGrab,
        Poke,
        RayAndGaze,
        Ray,
        Gaze,
    }

    [CustomEditor(typeof(Interactable))]
    internal class InteractableEditor : UnityEditor.Editor
    {
        private class Styles
        {
            public static readonly GUIStyle detectableLink = new GUIStyle(EditorStyles.label);
            public static readonly GUIStyle foldoutHeader = new GUIStyle(EditorStyles.foldout);
            public static readonly GUIStyle customizationHeader = new GUIStyle(EditorStyles.foldout)
            {
                font = EditorStyles.largeLabel.font,
                fontSize = EditorStyles.largeLabel.fontSize,
                fontStyle = FontStyle.Bold,
            };
            public static readonly GUIStyle modalityCard = new GUIStyle(EditorStyles.helpBox)
            {
                padding = new RectOffset(1, 1, 1, 1),
            };
            public static readonly GUIStyle modalityBody = new GUIStyle
            {
                padding = new RectOffset(10, 10, 8, 10),
            };
            public static readonly GUIStyle modalityHeading = new GUIStyle(EditorStyles.boldLabel)
            {
                fontSize = 14,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = true,
            };
            public static readonly GUIStyle validationTitle = new GUIStyle(EditorStyles.wordWrappedLabel)
            {
                fontStyle = FontStyle.Bold,
            };
            public static readonly GUIStyle actionButton = new GUIStyle(EditorStyles.miniButton)
            {
                padding = new RectOffset(24, 8, 0, 0),
            };
            public static readonly GUIStyle enabledButton = new GUIStyle(actionButton);
            public static readonly GUIStyle pickerQuestion = new GUIStyle(EditorStyles.wordWrappedLabel)
            {
                alignment = TextAnchor.MiddleCenter,
            };
            public static readonly GUIStyle pickerCardTitle = new GUIStyle(EditorStyles.boldLabel)
            {
                alignment = TextAnchor.MiddleCenter,
            };

            static Styles()
            {
                foldoutHeader.fontStyle = FontStyle.Bold;
                validationTitle.margin.left = 3;

                Color enabledColor = EditorGUIUtility.isProSkin
                    ? new Color32(126, 216, 143, 255)
                    : new Color32(26, 99, 48, 255);
                enabledButton.normal.textColor = enabledColor;
                enabledButton.hover.textColor = enabledColor;
                enabledButton.active.textColor = enabledColor;
                enabledButton.focused.textColor = enabledColor;
            }
        }

        private const float LinkButtonWidth = 24f;
        private const float FoldoutArrowWidth = 14f;
        private const float SetupIndent = 20f;
        private const float BannerAspectRatio = 3.6f;
        private const float ActionButtonHeight = 18f;
        private const float ActionButtonWidth = 90f;
        private const float SimplifiedEditorButtonWidth = 144f;
        private const string BannerPath = "Packages/com.meta.xr.sdk.interaction.physical/Editor/Banners/";
        private const string IconPath = "Packages/com.meta.xr.sdk.interaction.physical/Editor/Icons/";
        private const string SimplifiedEditorPreference = "Meta.XR.Interaction.InteractableEditor.Simplified";

        private sealed class SetupValidation
        {
            private readonly List<(SetupValidationGroup Group, string Message, MessageType Type,
                Action DrawActions, Action DrawDetails)> _items = new();
            private readonly Action _drawFixAll;

            public SetupValidation(InterfaceReferenceFields interfaceFields, Action drawFixAll = null)
            {
                InterfaceFields = interfaceFields;
                _drawFixAll = drawFixAll;
            }

            /// <summary>Draws the interface-typed fields in validation details.</summary>
            public InterfaceReferenceFields InterfaceFields { get; }

            public void Add(string message, MessageType type, Action drawActions = null, Action drawDetails = null,
                SetupValidationGroup group = SetupValidationGroup.Shared)
            {
                _items.Add((group, message, type, drawActions, drawDetails));
            }

            public void Draw()
            {
                if (_items.Count == 0 && _drawFixAll == null)
                {
                    return;
                }

                EditorGUILayout.Space(6f);
                using var section = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField("Setup Validation", EditorStyles.boldLabel, GUILayout.ExpandWidth(true));
                    _drawFixAll?.Invoke();
                }

                foreach (var item in _items.OrderBy(item => item.Group))
                {
                    DrawItem(item.Message, item.Type, item.DrawActions, item.DrawDetails);
                }
            }

            private static void DrawItem(string message, MessageType type, Action drawActions, Action drawDetails)
            {
                using var box = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
                using (new EditorGUILayout.HorizontalScope())
                {
                    string icon = type switch
                    {
                        MessageType.Error => "console.erroricon",
                        MessageType.Warning => "console.warnicon",
                        _ => "console.infoicon",
                    };
                    float iconSize = EditorGUIUtility.singleLineHeight + 2f;
                    Rect iconRect = GUILayoutUtility.GetRect(iconSize, iconSize,
                        GUILayout.Width(iconSize), GUILayout.Height(iconSize), GUILayout.ExpandWidth(false));
                    if (Event.current.type == EventType.Repaint)
                    {
                        GUI.DrawTexture(iconRect, EditorGUIUtility.IconContent(icon).image, ScaleMode.ScaleToFit);
                    }
                    EditorGUILayout.LabelField(message, Styles.validationTitle, GUILayout.ExpandWidth(true));
                    drawActions?.Invoke();
                }
                drawDetails?.Invoke();
            }
        }

        private static bool DrawValidationButton(string label, string tooltip = null) =>
            GUILayout.Button(new GUIContent(label, tooltip), EditorStyles.miniButton, GUILayout.ExpandWidth(false));

        private static SetupValidationGroup GrabValidationGroup(GrabMethods methods) => methods switch
        {
            GrabMethods.Near => SetupValidationGroup.NearGrab,
            GrabMethods.Distance => SetupValidationGroup.DistanceGrab,
            GrabMethods.Gaze => SetupValidationGroup.GazeGrab,
            _ => SetupValidationGroup.Shared,
        };

        private static SetupValidationGroup PointingValidationGroup(PointingMethods methods) => methods switch
        {
            PointingMethods.Poke => SetupValidationGroup.Poke,
            PointingMethods.Ray => SetupValidationGroup.Ray,
            PointingMethods.Gaze => SetupValidationGroup.Gaze,
            PointingMethods.RayAndGaze => SetupValidationGroup.RayAndGaze,
            _ => SetupValidationGroup.Shared,
        };

        private static readonly (InteractionModality Category, string Label, string Banner, string Description)[] SimplifiedCategories =
        {
            (InteractionModality.Grab, "Grab", "Grab.jpg", "Let users pick up, move, and rotate this object."),
            (InteractionModality.Ray, "3D Pointing", "DistancePointing.jpg",
                "Let users target this 3D object with a ray or their gaze."),
            (InteractionModality.CanvasRay, "UI Pointing", "Poke.jpg",
                "Let users press this UI panel with a fingertip or target it with a ray or their gaze."),
        };

        private static readonly Dictionary<string, Texture2D> _banners = new();
        private static Texture2D _enabledIcon;
        private static Texture2D _disabledIcon;

        private static readonly (GrabMethods Method, GUIContent Content)[] GrabMethodOptions =
        {
            (GrabMethods.Distance, new GUIContent("Distance Grab", "Aim at this object and grab it from a distance.")),
            (GrabMethods.Near, new GUIContent("Near Grab", "Reach toward this object and grab it up close.")),
            (GrabMethods.Gaze, new GUIContent("Gaze Grab", "Look at this object and make a grab gesture to pick it up.")),
        };

        private static readonly (PointingMethods Method, GUIContent Content)[] PointingMethodOptions =
        {
            (PointingMethods.Poke, new GUIContent("Poke (Near Pointing)", "Press this UI panel with a fingertip.")),
            (PointingMethods.Ray, new GUIContent("Ray (Distance Pointing)", "Aim a ray at this object to point at or select it.")),
            (PointingMethods.Gaze, new GUIContent("Gaze Pointing", "Look at this object to target it for selection.")),
        };

        private static readonly (PointingMethods Method, GUIContent Content)[] Pointing3DMethodOptions =
            PointingMethodOptions.Where(option => option.Method != PointingMethods.Poke).ToArray();

        private Interactable Interactable => target as Interactable;
        private readonly InteractableSettings _settings = new();
        private MeshFilter _spotlightMesh;
        private InteractionModality? _interactionChoice;

        private static bool ShowSimplifiedEditor
        {
            get => EditorPrefs.GetBool(SimplifiedEditorPreference, true);
            set => EditorPrefs.SetBool(SimplifiedEditorPreference, value);
        }

        public override void OnInspectorGUI()
        {
            bool showSimplified = ShowSimplifiedEditor;
            DrawViewToggle(showSimplified);

            if (showSimplified)
            {
                DrawSimplifiedMode();
            }
            else
            {
                DrawDefaultInspector();
            }
        }

        private void DrawViewToggle(bool showSimplified)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                string message = showSimplified
                    ? "You're viewing the simplified editor."
                    : "You're viewing the regular Unity Inspector.";
                EditorGUILayout.LabelField(message, EditorStyles.wordWrappedMiniLabel, GUILayout.ExpandWidth(true));
                string label = showSimplified ? "Simplified Editor On" : "Simplified Editor Off";
                string tooltip = showSimplified ? "Show the regular Unity Inspector." : "Show the simplified editor.";
                if (DrawCheckboxButton(showSimplified, label, tooltip, SimplifiedEditorButtonWidth))
                {
                    ShowSimplifiedEditor = !showSimplified;
                    RefreshHideFlags(Interactable);
                    EditorApplication.delayCall += ActiveEditorTracker.sharedTracker.ForceRebuild;
                    GUIUtility.ExitGUI();
                }
            }
            EditorGUILayout.Space();
        }

        internal static string ModalityLabel(InteractionModality modality) =>
            modality is InteractionModality.Ray or InteractionModality.CanvasRay ? "Distance Pointing" : modality.ToString();

        internal static string CategoryLabel(InteractionModality category) =>
            SimplifiedCategories.First(item => item.Category == category).Label;

        private readonly struct MethodsFoldout
        {
            private enum State
            {
                Open,
                ClosedWhileBlocked,
                ClosedWhileEnabled,
            }

            private readonly string _sessionKey;
            private readonly string _preferenceKey;

            public MethodsFoldout(Interactable interactable, GlobalObjectId objectId, InteractionModality category)
            {
                string prefix = $"Meta.XR.Interaction.InteractableEditor.MethodsFoldout.{category}.";
                _sessionKey = prefix + interactable.GetInstanceID();
                _preferenceKey = objectId.targetObjectId != 0 && !objectId.assetGUID.Empty() ? prefix + objectId : null;
            }

            public void Reset()
            {
                if (GetState() != State.Open)
                {
                    SetState(State.Open);
                }
            }

            public bool IsExpanded(bool enabled)
            {
                State state = GetState();
                if (enabled && state == State.ClosedWhileBlocked)
                {
                    SetState(State.Open);
                    return true;
                }
                if (!enabled && state == State.ClosedWhileEnabled)
                {
                    SetState(State.ClosedWhileBlocked);
                }
                return state == State.Open;
            }

            public void SetExpanded(bool expanded, bool enabled)
            {
                State closedState = enabled ? State.ClosedWhileEnabled : State.ClosedWhileBlocked;
                SetState(expanded ? State.Open : closedState);
            }

            private State GetState()
            {
                int sessionState = SessionState.GetInt(_sessionKey, -1);
                if (_preferenceKey == null)
                {
                    return sessionState == -1 ? State.Open : (State)sessionState;
                }
                if (sessionState != -1)
                {
                    EditorPrefs.SetInt(_preferenceKey, sessionState);
                    SessionState.EraseInt(_sessionKey);
                    return (State)sessionState;
                }
                return (State)EditorPrefs.GetInt(_preferenceKey, (int)State.Open);
            }

            private void SetState(State state)
            {
                if (_preferenceKey == null)
                {
                    SessionState.SetInt(_sessionKey, (int)state);
                }
                else
                {
                    EditorPrefs.SetInt(_preferenceKey, (int)state);
                }
            }
        }

        private void DrawSimplifiedMode()
        {
            Interactable interactable = Interactable;
            InteractionModality? savedCategory = SimplifiedSetup.GetSetupCategory(interactable, out bool hasConflict);
            if (hasConflict)
            {
                DrawInteractionPicker(interactable, hasConflict: true);
                return;
            }

            var objectId = GlobalObjectId.GetGlobalObjectIdSlow(interactable);
            foreach (var option in SimplifiedCategories)
            {
                if (option.Category != savedCategory)
                {
                    new MethodsFoldout(interactable, objectId, option.Category).Reset();
                }
            }
            if (!savedCategory.HasValue)
            {
                DrawInteractionPicker(interactable, hasConflict: false);
                return;
            }

            InteractionModality category = savedCategory.Value;
            bool isGrab = category == InteractionModality.Grab;
            if (Event.current.type == EventType.Layout)
            {
                _settings.InterfaceFields.ApplyPending();
                if (SimplifiedSetup.CompletePending(interactable, isGrab ? null : category))
                {
                    RefreshHideFlags(interactable);
                }
            }

            _interactionChoice = null;
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Go Back", GUILayout.ExpandWidth(false)))
                {
                    SimplifiedSetup.RemoveInteractionEntries(interactable);
                    RefreshHideFlags(interactable);
                    GUIUtility.ExitGUI();
                }
                EditorGUILayout.LabelField("Choose another interaction type", EditorStyles.wordWrappedMiniLabel);
            }

            var linkedColliders = new List<Collider>();
            bool hasCollider = InteractableDetectionUtils.ResolveInteractableToColliders(interactable, linkedColliders);
            var canvasElements = category == InteractionModality.CanvasRay
                ? SimplifiedSetup.GetConnectedPointingElements(interactable)
                    .Where(connection => connection.Element is PointableCanvas or PointableCanvasMesh).ToArray()
                : Array.Empty<(PointingMethods Methods, Component Element)>();
            SetupValidation validation = CollectSetupValidation(_settings.InterfaceFields, interactable, category,
                linkedColliders, canvasElements, out bool hasCanvasModule);
            GrabMethods readyGrab = hasCollider && isGrab ? SimplifiedSetup.GetReadyGrabMethods(interactable) : GrabMethods.None;
            PointingMethods readyPointing = hasCollider && !isGrab
                ? SimplifiedSetup.GetReadyPointingMethods(interactable, category, hasCanvasModule)
                : PointingMethods.None;
            bool isEnabled = isGrab ? readyGrab != GrabMethods.None : readyPointing != PointingMethods.None;
            void DrawCategorySetup()
            {
                var methodsFoldout = new MethodsFoldout(interactable, objectId, category);
                bool hasMethods = isGrab
                    ? DrawGrabMethods(interactable, readyGrab, methodsFoldout)
                    : DrawPointingMethods(interactable, category, readyPointing, methodsFoldout);
                _settings.DrawSetupReferences(interactable, category, linkedColliders, canvasElements);
                if (!hasMethods)
                {
                    validation.Add(isGrab ? "Select at least one Grab method." : "Select at least one Pointing method.",
                        MessageType.Warning);
                }
                if (isGrab)
                {
                    AddGazeSpotlightOffer(validation, interactable);
                }
                validation.Draw();
                if (category == InteractionModality.Ray)
                {
                    _settings.DrawPointingActions(interactable);
                }
                _settings.Draw(interactable, category);
            }

            var item = SimplifiedCategories.First(option => option.Category == category);
            DrawCategoryCard(interactable, category, item.Banner, item.Description, isEnabled, DrawCategorySetup);
        }

        private void DrawInteractionPicker(Interactable interactable, bool hasConflict)
        {
            string prompt = hasConflict ? "This Interactable has more than one interaction type. Choose one to keep."
                : "What type of interaction would you like to add to this object?";
            EditorGUILayout.LabelField(prompt, Styles.pickerQuestion);
            const float gap = 8f;
            const float padding = 8f;
            const float minCardWidth = 128f;
            const float maxCardWidth = 184f;
            const float thumbnailAspectRatio = 1.25f;
            float availableWidth = Mathf.Max(2f * padding + 1f, EditorGUIUtility.currentViewWidth - 36f);
            int columns = Mathf.Clamp(Mathf.FloorToInt((availableWidth + gap) / (minCardWidth + gap)), 1, SimplifiedCategories.Length);
            float cardWidth = Mathf.Min(maxCardWidth, (availableWidth - gap * (columns - 1)) / columns);
            float contentWidth = cardWidth - 2f * padding;
            float thumbnailHeight = contentWidth / thumbnailAspectRatio;
            float titleHeight = EditorGUIUtility.singleLineHeight;
            float descriptionHeight = SimplifiedCategories.Max(item =>
                EditorStyles.wordWrappedMiniLabel.CalcHeight(new GUIContent(item.Description), contentWidth));
            float cardHeight = 2f * padding + thumbnailHeight + gap + titleHeight + descriptionHeight;

            for (int rowStart = 0; rowStart < SimplifiedCategories.Length; rowStart += columns)
            {
                EditorGUILayout.Space(gap);
                using var row = new EditorGUILayout.HorizontalScope();
                GUILayout.FlexibleSpace();
                int rowEnd = Mathf.Min(rowStart + columns, SimplifiedCategories.Length);
                for (int i = rowStart; i < rowEnd; i++)
                {
                    if (i != rowStart)
                    {
                        GUILayout.Space(gap);
                    }

                    var item = SimplifiedCategories[i];
                    Rect card = GUILayoutUtility.GetRect(cardWidth, cardHeight, GUILayout.Width(cardWidth));
                    if (GUI.Button(card, GUIContent.none, GUIStyle.none))
                    {
                        _interactionChoice = item.Category;
                    }
                    if (Event.current.type != EventType.Repaint)
                    {
                        continue;
                    }

                    DrawInteractionCardBorder(card, _interactionChoice == item.Category);
                    var thumbnail = new Rect(card.x + padding, card.y + padding, contentWidth, thumbnailHeight);
                    DrawBanner(item.Banner, thumbnail, cornerRadius: 6f);
                    var title = new Rect(thumbnail.x, thumbnail.yMax + gap, contentWidth, titleHeight);
                    GUI.Label(title, item.Label, Styles.pickerCardTitle);
                    GUI.Label(new Rect(title.x, title.yMax, contentWidth, descriptionHeight), item.Description,
                        EditorStyles.wordWrappedMiniLabel);
                }
                GUILayout.FlexibleSpace();
            }

            EditorGUILayout.Space(gap);
            using var nextRow = new EditorGUILayout.HorizontalScope();
            GUILayout.FlexibleSpace();
            using (new EditorGUI.DisabledScope(!_interactionChoice.HasValue))
            {
                if (GUILayout.Button("Next", EditorStyles.miniButton, GUILayout.ExpandWidth(false)) &&
                    _interactionChoice is InteractionModality category)
                {
                    _interactionChoice = null;
                    SimplifiedSetup.SelectCategory(interactable, category);
                    RefreshHideFlags(interactable);
                    GUIUtility.ExitGUI();
                }
            }
            GUILayout.FlexibleSpace();
        }

        private static void DrawInteractionCardBorder(Rect card, bool selected)
        {
            const float radius = 9f;
            bool darkSkin = EditorGUIUtility.isProSkin;
            Color background = darkSkin ? new Color32(56, 56, 56, 255) : new Color32(229, 229, 229, 255);
            Color border = darkSkin ? new Color32(86, 86, 86, 255) : new Color32(180, 180, 180, 255);
            float thickness = 1f;
            if (selected)
            {
                border = darkSkin ? new Color32(104, 179, 255, 255) : new Color32(12, 100, 196, 255);
                thickness = 2f;
            }

            GUI.DrawTexture(card, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, border, 0f, radius);
            var inner = new Rect(card.x + thickness, card.y + thickness, card.width - 2f * thickness, card.height - 2f * thickness);
            GUI.DrawTexture(inner, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, background, 0f, radius - thickness);
        }

        private static SetupValidation CollectSetupValidation(InterfaceReferenceFields interfaceFields,
            Interactable interactable, InteractionModality category, List<Collider> linkedColliders,
            (PointingMethods Methods, Component Element)[] canvasElements,
            out bool hasCanvasModule)
        {
            bool isGrab = category == InteractionModality.Grab;
            bool pokeSetup = category == InteractionModality.CanvasRay &&
                SimplifiedSetup.HasSetup(interactable, InteractionModality.Poke);
            bool pokeHasCanvas = pokeSetup && SimplifiedSetup.HasPokeCanvas(interactable);
            bool distanceSetup = !isGrab && SimplifiedSetup.HasSetup(interactable, category);
            bool needsCollider = (isGrab || pokeHasCanvas || distanceSetup) && linkedColliders.Count == 0;
            List<GameObject> unlinkedColliders = needsCollider
                ? SimplifiedSetup.FindUnlinkedColliderSources(interactable, linkedColliders) : null;
            RectTransform pokePanel = pokeHasCanvas && !SimplifiedSetup.HasUsablePokeSurface(interactable)
                ? SimplifiedSetup.GetFlatPokePanel(interactable) : null;
            var canvasFix = canvasElements.Length > 0
                ? InteractableSceneSetup.GetCanvasFix(interactable) : default;
            hasCanvasModule = canvasFix.Label == null;
            GrabMethods grab = isGrab ? SimplifiedSetup.GetGrabMethods(interactable) : GrabMethods.None;
            PointingMethods pointing = isGrab
                ? PointingMethods.None : SimplifiedSetup.GetPointingSelection(interactable, category);
            if (!pokeHasCanvas)
            {
                pointing &= ~PointingMethods.Poke;
            }
            var fixes = CollectSetupFixes(interactable, unlinkedColliders, pokePanel, canvasFix);
            var validation = new SetupValidation(interfaceFields,
                fixes.Count >= 2 ? () => DrawFixAll(interactable, fixes) : null);
            SetupValidationGroup categoryGroup = isGrab ? GrabValidationGroup(grab) : PointingValidationGroup(pointing);
            if (needsCollider)
            {
                AddMissingColliderWarning(validation, interactable, unlinkedColliders, categoryGroup);
            }
            if (category == InteractionModality.CanvasRay)
            {
                SetupValidationGroup distanceGroup = PointingValidationGroup(pointing & PointingMethods.RayAndGaze);
                AddUIPointingWarnings(validation, interactable, pokeSetup, pokeHasCanvas, distanceSetup, distanceGroup);
                AddGraphicRaycasterWarnings(validation, interactable, canvasElements);
                AddGazeCanvasWarning(validation, interactable, canvasElements);
                if (canvasFix.Label != null)
                {
                    PointingMethods canvasMethods = canvasElements.Aggregate(PointingMethods.None,
                        (methods, element) => methods | element.Methods);
                    AddSceneFix(validation, interactable, canvasFix, canvasMethods);
                }
            }
            else
            {
                AddModalityWarnings(validation, interactable, category, categoryGroup);
            }
            AddRigWarnings(validation, interactable, InteractableSceneSetup.GetRigWarnings(interactable, grab, pointing)
                .Select(warning => (warning.Group == SetupValidationGroup.Shared ? categoryGroup : warning.Group, warning.Message)));
            return validation;
        }

        private static void AddGraphicRaycasterWarnings(SetupValidation validation, Interactable interactable,
            IEnumerable<(PointingMethods Methods, Component Element)> elements)
        {
            var canvases = elements.Select(connection => (connection.Methods, connection.Element,
                    Canvas: SimplifiedSetup.GetPointingTargetCanvas(connection.Element)))
                .Where(target => target.Canvas != null && target.Canvas.isActiveAndEnabled &&
                    (target.Element is PointableCanvasMesh || target.Canvas.renderMode == RenderMode.WorldSpace))
                .GroupBy(target => target.Canvas);
            foreach (var targets in canvases)
            {
                Canvas canvas = targets.Key;
                PointingMethods methods = targets.Aggregate(PointingMethods.None, (selected, target) => selected | target.Methods);
                SetupValidationGroup group = PointingValidationGroup(methods);
                if (canvas.TryGetComponent(out GraphicRaycaster raycaster))
                {
                    if (!raycaster.isActiveAndEnabled)
                    {
                        validation.Add($"Enable the Graphic Raycaster on '{canvas.name}'.", MessageType.Error,
                            group: group);
                    }
                    continue;
                }

                void DrawAddRaycaster()
                {
                    if (DrawValidationButton("Add", "Add a Graphic Raycaster to this Canvas."))
                    {
                        ApplySetupFixes(interactable, "Add Graphic Raycaster",
                            new Func<GameObject>[] { () => Undo.AddComponent<GraphicRaycaster>(canvas.gameObject).gameObject });
                    }
                }
                validation.Add($"'{canvas.name}' needs a Graphic Raycaster.", MessageType.Error,
                    EditorUtility.IsPersistent(canvas) ? null : DrawAddRaycaster, group: group);
            }
        }

        private static void AddGazeCanvasWarning(SetupValidation validation, Interactable interactable,
            IEnumerable<(PointingMethods Methods, Component Element)> elements)
        {
            var targets = elements.Where(connection => connection.Methods.HasFlag(PointingMethods.Gaze))
                .Select(connection => (connection.Element, Canvas: SimplifiedSetup.GetGazeTargetCanvas(connection.Element)))
                .Where(target => target.Canvas != null)
                .ToArray();
            if (targets.All(target => SimplifiedSetup.HasUsableGazeCanvas(interactable, target.Element)))
            {
                return;
            }

            const string title = "Canvas gaze targeting required";
            const string action = "Set Up Gaze Targeting";
            var root = targets.FirstOrDefault(target =>
                targets.All(other => other.Canvas.transform.IsChildOf(target.Canvas.transform)));
            Canvas canvas = root.Canvas;
            CanvasMesh mesh = canvas != null ? SimplifiedSetup.GetGazeCanvasMesh(root.Element) : null;
            bool isMesh = root.Element is PointableCanvasMesh;
            if (canvas == null || targets.Any(target => (target.Element is PointableCanvasMesh) != isMesh ||
                SimplifiedSetup.GetGazeCanvasMesh(target.Element) != mesh))
            {
                validation.Add(title, MessageType.Error,
                    drawDetails: () => EditorGUILayout.LabelField(
                        "Use one Canvas hierarchy with a shared hit-test setup for Gaze Pointing.",
                        EditorStyles.wordWrappedMiniLabel),
                    group: SetupValidationGroup.Gaze);
                return;
            }

            Object meshSurface = mesh != null ? SimplifiedSetup.FindGazeMeshSurface(interactable, canvas, mesh) : null;
            bool needsMesh = isMesh && mesh == null;
            bool needsSurface = isMesh ? meshSurface == null :
                SimplifiedSetup.NeedsGazeSurfaceAssignment(interactable, canvas);
            bool canEdit = !EditorUtility.IsPersistent(canvas) && !EditorUtility.IsPersistent(interactable) &&
                canvas.gameObject.scene == interactable.gameObject.scene;

            void Apply(Object surface) => ApplySetupFixes(interactable, action,
                new Func<GameObject>[] { () => SimplifiedSetup.SetUpGazeTargeting(interactable, canvas,
                    targets.Select(target => target.Canvas), mesh, surface) });

            void DrawAction()
            {
                if (DrawValidationButton(action, "Add and wire the Canvas gaze targets."))
                {
                    Apply(meshSurface);
                }
            }

            void DrawDetails()
            {
                EditorGUILayout.LabelField("Set up gaze targeting so Gaze Pointing can select individual controls on this Canvas.",
                    EditorStyles.wordWrappedMiniLabel);
                if (!canEdit)
                {
                    return;
                }
                if (needsMesh)
                {
                    var assigned = EditorGUILayout.ObjectField("Canvas Mesh", null, typeof(CanvasMesh), true) as CanvasMesh;
                    if (assigned == null)
                    {
                        return;
                    }
                    if (SimplifiedSetup.IsGazeCanvasMeshFor(root.Element, assigned))
                    {
                        ApplySetupFixes(interactable, "Assign Canvas Mesh",
                            () => SimplifiedSetup.AssignGazeCanvasMesh(root.Element, assigned));
                    }
                    else
                    {
                        Debug.LogWarning("Choose an active Canvas Mesh that renders this Canvas.", assigned);
                    }
                }
                else if (needsSurface)
                {
                    DrawHitTestSurfaceField(validation, "Gaze", surface =>
                    {
                        if (InteractableSettings.TryResolveSurface(interactable, surface, PointingMethods.Gaze,
                            out Object resolved))
                        {
                            Apply(resolved);
                        }
                    });
                }
            }

            validation.Add(title, MessageType.Error, canEdit && !needsMesh && !needsSurface ? DrawAction : null,
                DrawDetails, SetupValidationGroup.Gaze);
        }

        private static List<(string Label, Func<GameObject> Apply)> CollectSetupFixes(
            Interactable interactable, List<GameObject> unlinkedColliders, RectTransform pokePanel,
            (string Label, Func<GameObject> Apply) canvasFix)
        {
            var fixes = new List<(string Label, Func<GameObject> Apply)>();
            if (unlinkedColliders != null)
            {
                if (unlinkedColliders.Count == 0)
                {
                    fixes.Add(GetColliderGeneration(interactable));
                }
                else
                {
                    fixes.Add(($"Link colliders on {string.Join(", ", unlinkedColliders.Select(target => $"'{target.name}'"))}.",
                        () => LinkColliders(interactable, unlinkedColliders)));
                }
            }
            if (pokePanel != null)
            {
                fixes.Add(($"Set up a Poke surface for '{pokePanel.name}'.",
                    () => SimplifiedSetup.GeneratePokeSurface(interactable)));
            }
            if (canvasFix.Apply != null)
            {
                fixes.Add(canvasFix);
            }
            return fixes;
        }

        private static void DrawFixAll(Interactable interactable,
            List<(string Label, Func<GameObject> Apply)> fixes)
        {
            if (!DrawValidationButton("Fix All", "Review all available setup fixes."))
            {
                return;
            }

            string changes = string.Join("\n", fixes.Select(fix => $"• {fix.Label}"));
            if (EditorUtility.DisplayDialog("Fix Interactable Setup", changes, "Fix All", "Cancel"))
            {
                ApplySetupFixes(interactable, "Fix Interactable Setup", fixes.Select(fix => fix.Apply));
            }
        }

        private static void AddSceneFix(SetupValidation validation, Interactable interactable, (string Label, Func<GameObject> Apply) fix,
            PointingMethods methods)
        {
            void DrawFix()
            {
                if (DrawValidationButton("Fix", "Fix Scene Canvas Setup."))
                {
                    ApplySetupFixes(interactable, "Fix Scene Canvas Setup", new[] { fix.Apply });
                }
            }
            validation.Add(fix.Label, MessageType.Warning, fix.Apply != null ? DrawFix : null,
                group: PointingValidationGroup(methods));
        }

        private static void AddRigWarnings(SetupValidation validation, Interactable interactable,
            IEnumerable<(SetupValidationGroup Group, string Message)> warnings)
        {
            foreach ((SetupValidationGroup group, string message) in warnings)
            {
                string key = $"Meta.XR.Interaction.InteractableEditor.RigWarning.{interactable.GetInstanceID()}.{message}";
                if (SessionState.GetBool(key, false))
                {
                    continue;
                }

                void DrawDismiss()
                {
                    if (DrawValidationButton("×", "Dismiss this rig warning."))
                    {
                        SessionState.SetBool(key, true);
                        GUIUtility.ExitGUI();
                    }
                }

                validation.Add(message, MessageType.Warning, DrawDismiss, group: group);
            }
        }

        internal static void ApplySetupFixes(Interactable interactable, string undoName, Action fix) =>
            ApplySetupFixes(interactable, undoName, new Func<GameObject>[]
            {
                () =>
                {
                    fix();
                    return null;
                },
            });

        internal static void ApplySetupFixes(Interactable interactable, string undoName, IEnumerable<Func<GameObject>> fixes)
        {
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(undoName);
            GameObject pingTarget = null;
            try
            {
                foreach (Func<GameObject> fix in fixes)
                {
                    GameObject candidate = fix();
                    if (pingTarget == null && IsSetupPingTarget(interactable, candidate))
                    {
                        pingTarget = candidate;
                    }
                }
                SimplifiedSetup.CleanUp(interactable);
            }
            catch
            {
                Undo.RevertAllDownToGroup(group);
                throw;
            }
            Undo.SetCurrentGroupName(undoName);
            Undo.CollapseUndoOperations(group);
            RefreshHideFlags(interactable);
            PingSetupTarget(interactable, pingTarget);
            // Exiting Layout would leave Repaint with a partial layout; the rest of that pass sees the fix instead.
            if (Event.current != null && Event.current.type is not (EventType.Layout or EventType.Repaint))
            {
                GUIUtility.ExitGUI();
            }
        }

        internal static bool IsSetupPingTarget(Interactable interactable, GameObject target)
        {
            if (target == null || (interactable != null && target == interactable.gameObject) ||
                !target.scene.isLoaded || EditorUtility.IsPersistent(target))
            {
                return false;
            }
            for (Transform current = target.transform; current != null; current = current.parent)
            {
                if ((current.gameObject.hideFlags & HideFlags.HideInHierarchy) != 0)
                {
                    return false;
                }
            }
            return true;
        }

        internal static void PingSetupTarget(Interactable interactable, GameObject target)
        {
            if (IsSetupPingTarget(interactable, target))
            {
                EditorApplication.delayCall += () =>
                {
                    if (IsSetupPingTarget(interactable, target))
                    {
                        EditorGUIUtility.PingObject(target);
                    }
                };
            }
        }

        private static void DrawCategoryCard(Interactable interactable, InteractionModality category, string banner,
            string description, bool isEnabled, Action drawSetup)
        {
            string label = CategoryLabel(category);
            EditorGUILayout.Space(8f);
            using var card = new EditorGUILayout.VerticalScope(Styles.modalityCard);
            DrawBanner(banner, GUILayoutUtility.GetAspectRect(BannerAspectRatio, GUILayout.ExpandWidth(true)));
            using var body = new EditorGUILayout.VerticalScope(Styles.modalityBody);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(label, Styles.modalityHeading, GUILayout.MinHeight(ActionButtonHeight),
                    GUILayout.ExpandWidth(true));
                using (new EditorGUI.DisabledScope(!isEnabled))
                {
                    if (DrawEnabledButton(isEnabled, label))
                    {
                        DisableCategory(interactable, category);
                    }
                }
            }
            EditorGUILayout.Space(2f);
            EditorGUILayout.LabelField(description, EditorStyles.wordWrappedLabel);
            drawSetup();
        }

        private static void AddUIPointingWarnings(SetupValidation validation, Interactable interactable,
            bool pokeSetup, bool pokeHasCanvas, bool distanceSetup, SetupValidationGroup distanceGroup)
        {
            Canvas pokeCanvas = pokeHasCanvas
                ? SimplifiedSetup.GetScreenSpaceCanvas(interactable, InteractionModality.Poke) : null;
            Canvas distanceCanvas = distanceSetup
                ? SimplifiedSetup.GetScreenSpaceCanvas(interactable, InteractionModality.CanvasRay) : null;
            Object distanceElement = SimplifiedSetup.GetElement(interactable, InteractionModality.CanvasRay);
            if (distanceGroup == SetupValidationGroup.RayAndGaze &&
                distanceElement != null)
            {
                Canvas targetCanvas = SimplifiedSetup.GetPointingTargetCanvas(distanceElement);
                PointingMethods methods = SimplifiedSetup.GetConnectedPointingElements(interactable)
                    .Where(connection => connection.Element == distanceElement || (targetCanvas != null &&
                        SimplifiedSetup.GetPointingTargetCanvas(connection.Element) == targetCanvas))
                    .Aggregate(PointingMethods.None, (selected, connection) => selected | connection.Methods);
                distanceGroup = PointingValidationGroup(methods & PointingMethods.RayAndGaze);
            }
            if (pokeCanvas != null && pokeCanvas == distanceCanvas)
            {
                AddScreenSpaceCanvasWarning(validation, interactable, pokeCanvas, SetupValidationGroup.Shared,
                    InteractionModality.Poke, InteractionModality.CanvasRay);
            }
            else
            {
                if (pokeCanvas != null)
                {
                    AddScreenSpaceCanvasWarning(validation, interactable, pokeCanvas, SetupValidationGroup.Poke,
                        InteractionModality.Poke);
                }
                if (distanceCanvas != null)
                {
                    AddScreenSpaceCanvasWarning(validation, interactable, distanceCanvas, distanceGroup,
                        InteractionModality.CanvasRay);
                }
            }

            bool pokeNeedsCanvas = pokeSetup && pokeCanvas == null && !SimplifiedSetup.HasAssignedPokeCanvas(interactable);
            bool distanceNeedsCanvas = distanceSetup && distanceCanvas == null &&
                (distanceElement == null || (distanceElement is PointableCanvas pointableCanvas && pointableCanvas.Canvas == null));
            if (pokeNeedsCanvas && distanceNeedsCanvas)
            {
                AddCanvasAssignmentWarning(validation, interactable, SetupValidationGroup.Shared,
                    InteractionModality.Poke, InteractionModality.CanvasRay);
            }
            else if (pokeNeedsCanvas)
            {
                AddCanvasAssignmentWarning(validation, interactable, SetupValidationGroup.Poke, InteractionModality.Poke);
            }
            else if (distanceNeedsCanvas)
            {
                AddCanvasAssignmentWarning(validation, interactable, distanceGroup, InteractionModality.CanvasRay);
            }

            if (pokeSetup && !pokeNeedsCanvas)
            {
                AddModalityWarnings(validation, interactable, InteractionModality.Poke, SetupValidationGroup.Poke,
                    checkReceiver: pokeCanvas == null);
            }
            if (distanceSetup && !distanceNeedsCanvas)
            {
                AddModalityWarnings(validation, interactable, InteractionModality.CanvasRay, distanceGroup,
                    checkReceiver: distanceCanvas == null);
                if (distanceCanvas == null && distanceGroup == SetupValidationGroup.Ray &&
                    !SimplifiedSetup.HasAssignedPointingSurface(interactable) &&
                    SimplifiedSetup.GetUIDistanceTarget(interactable) is Component target &&
                    SimplifiedSetup.GetGazeTargetCanvas(target) is Canvas canvas && canvas != null &&
                    canvas.gameObject.scene == interactable.gameObject.scene)
                {
                    validation.Add("Assign a hit-test surface for Ray on this Canvas.", MessageType.Warning,
                        drawDetails: () => DrawHitTestSurfaceField(validation, "Ray",
                            surface => InteractableSettings.AssignSurface(interactable, surface, PointingMethods.Ray)),
                        group: SetupValidationGroup.Ray);
                }
            }
        }

        private static void DrawHitTestSurfaceField(SetupValidation validation, string key, Action<Object> assign) =>
            DrawSurfaceField(validation, $"HitTestSurface:{key}", "Hit-Test Surface",
                "Assign the surface used to hit-test this Canvas.", typeof(ISurface), assign);

        private static void DrawSurfaceField(SetupValidation validation, string key, string label, string tooltip,
            Type interfaceType, Action<Object> assign)
        {
            using var row = new EditorGUILayout.HorizontalScope();
            GUILayout.Space(SetupIndent);
            validation.InterfaceFields.Draw(key, new GUIContent(label, tooltip), interfaceType, null, assign);
        }

        private static void DrawBanner(string fileName, Rect rect, float cornerRadius = 0f)
        {
            if (!_banners.TryGetValue(fileName, out Texture2D banner) || banner == null)
            {
                banner = AssetDatabase.LoadAssetAtPath<Texture2D>(BannerPath + fileName);
                _banners[fileName] = banner;
            }
            if (banner != null && Event.current.type == EventType.Repaint)
            {
                GUI.DrawTexture(rect, banner, ScaleMode.ScaleAndCrop, true, 0f, Color.white, 0f, cornerRadius);
            }
        }

        private void AddGazeSpotlightOffer(SetupValidation validation, Interactable interactable)
        {
            if (!SimplifiedSetup.GetGrabMethods(interactable).HasFlag(GrabMethods.Gaze) ||
                SimplifiedSetup.IsGazeSpotlightDismissed(interactable))
            {
                return;
            }
            MeshFilter[] meshes = SimplifiedSetup.FindGazeSpotlightMeshes(interactable);
            Material material = meshes.Length > 0 ? SimplifiedSetup.GetGazeSpotlightMaterial() : null;
            if (material == null)
            {
                return;
            }

            void DrawActions()
            {
                if (DrawValidationButton("Add Spotlight", "Add a spotlight that follows gaze on this object."))
                {
                    MeshFilter mesh = meshes[Mathf.Max(0, Array.IndexOf(meshes, _spotlightMesh))];
                    ApplySetupFixes(interactable, "Add Gaze Spotlight",
                        new Func<GameObject>[] { () => SimplifiedSetup.AddGazeSpotlight(interactable, mesh, material) });
                }
                if (DrawValidationButton("×", "Dismiss the Gaze Spotlight suggestion."))
                {
                    SimplifiedSetup.DismissGazeSpotlight(interactable);
                    GUIUtility.ExitGUI();
                }
            }

            void DrawMeshChoice()
            {
                int index = Mathf.Max(0, Array.IndexOf(meshes, _spotlightMesh));
                index = EditorGUILayout.Popup("Spotlight Mesh", index, meshes.Select(mesh => mesh.name).ToArray());
                _spotlightMesh = meshes[index];
            }
            validation.Add("Add a hover spotlight for Gaze Grab.", MessageType.Info, DrawActions,
                meshes.Length > 1 ? DrawMeshChoice : null, SetupValidationGroup.GazeGrab);
        }

        private static void DisableCategory(Interactable interactable, InteractionModality category)
        {
            if (category == InteractionModality.Grab)
            {
                SimplifiedSetup.TurnOff(interactable, category);
            }
            else
            {
                SimplifiedSetup.SetPointingSelection(interactable, category, PointingMethods.None);
            }
            RefreshHideFlags(interactable);
            GUIUtility.ExitGUI();
        }

        private static bool DrawGrabMethods(Interactable interactable, GrabMethods ready, MethodsFoldout foldout)
        {
            GrabMethods methods = SimplifiedSetup.GetGrabMethods(interactable);
            GrabMethods? changed = DrawMethodToggles("Grab Methods", methods, ready, GrabMethodOptions, foldout);
            if (changed.HasValue)
            {
                SetGrabSelection(interactable, methods ^ changed.Value);
            }
            return methods != GrabMethods.None;
        }

        private static void SetGrabSelection(Interactable interactable, GrabMethods selected)
        {
            if (selected == GrabMethods.None)
            {
                DisableCategory(interactable, InteractionModality.Grab);
                return;
            }
            SimplifiedSetup.SetGrabMethods(interactable, selected);
            GUIUtility.ExitGUI();
        }

        private static bool DrawPointingMethods(Interactable interactable, InteractionModality category,
            PointingMethods ready, MethodsFoldout foldout)
        {
            PointingMethods methods = SimplifiedSetup.GetPointingSelection(interactable, category);
            var options = category == InteractionModality.CanvasRay ? PointingMethodOptions : Pointing3DMethodOptions;
            PointingMethods? changed = DrawMethodToggles("Pointing Methods", methods, ready, options, foldout);
            if (changed.HasValue)
            {
                SimplifiedSetup.SetPointingSelection(interactable, category, methods ^ changed.Value);
                RefreshHideFlags(interactable);
                GUIUtility.ExitGUI();
            }
            return methods != PointingMethods.None;
        }

        private static T? DrawMethodToggles<T>(string title, T selected, T ready, (T Method, GUIContent Content)[] options,
            MethodsFoldout foldout) where T : struct, Enum
        {
            EditorGUILayout.Space(6f);
            using var section = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
            bool enabled = !EqualityComparer<T>.Default.Equals(ready, default);
            bool expanded = foldout.IsExpanded(enabled);
            bool showMethods = DrawFoldoutHeader(expanded, title);
            if (showMethods != expanded)
            {
                foldout.SetExpanded(showMethods, enabled);
                GUIUtility.ExitGUI();
            }
            if (!expanded)
            {
                return null;
            }

            T? changed = null;
            foreach ((T method, GUIContent content) in options)
            {
                EditorGUILayout.Space(4f);
                using var row = new EditorGUILayout.HorizontalScope();
                using (new EditorGUILayout.VerticalScope())
                {
                    EditorGUILayout.LabelField(content, EditorStyles.linkLabel);
                    EditorGUILayout.LabelField(content.tooltip, EditorStyles.wordWrappedMiniLabel);
                }
                bool isEnabled = ready.HasFlag(method);
                bool isPending = selected.HasFlag(method) && !isEnabled;
                bool clicked = isPending
                    ? DrawActionButton("Pending", "Fix the issues in Setup Validation to enable this method. Click to turn it off.",
                        EditorGUIUtility.IconContent("console.warnicon").image, Styles.actionButton, Color.white)
                    : DrawEnabledButton(isEnabled, content.text);
                if (clicked)
                {
                    changed = method;
                }
            }

            return changed;
        }

        internal static bool DrawFoldoutHeader(bool expanded, string title, bool useLargeTitle = false)
        {
            using var indent = new EditorGUI.IndentLevelScope();
            return EditorGUILayout.Foldout(expanded, title, true, useLargeTitle ? Styles.customizationHeader : Styles.foldoutHeader);
        }

        private static bool DrawEnabledButton(bool isEnabled, string name)
        {
            string label = isEnabled ? "Enabled" : "Disabled";
            string action = isEnabled ? "Disable" : "Enable";
            return DrawCheckboxButton(isEnabled, label, $"{action} {name}.");
        }

        private static bool DrawCheckboxButton(bool isChecked, string label, string tooltip, float width = ActionButtonWidth)
        {
            if (_enabledIcon == null || _disabledIcon == null)
            {
                _enabledIcon = AssetDatabase.LoadAssetAtPath<Texture2D>(IconPath + "ovr_checkbox_selected.png");
                _disabledIcon = AssetDatabase.LoadAssetAtPath<Texture2D>(IconPath + "ovr_checkbox.png");
            }

            Texture2D icon = isChecked ? _enabledIcon : _disabledIcon;
            GUIStyle buttonStyle = isChecked ? Styles.enabledButton : Styles.actionButton;
            Color iconColor = buttonStyle.normal.textColor;
            iconColor.a *= 0.8f;
            return DrawActionButton(label, tooltip, icon, buttonStyle, iconColor, width);
        }

        private static bool DrawActionButton(string label, string tooltip, Texture icon, GUIStyle style, Color iconColor,
            float width = ActionButtonWidth)
        {
            Rect rect = GUILayoutUtility.GetRect(width, ActionButtonHeight, style, GUILayout.Width(width));
            return DrawActionButton(rect, label, tooltip, icon, style, iconColor);
        }

        internal static bool DrawColliderLinkButton(Rect rect, bool linked, string tooltip)
        {
            GUIStyle style = linked ? Styles.enabledButton : Styles.actionButton;
            Color iconColor = style.normal.textColor;
            iconColor.a *= GUI.enabled ? 0.8f : 0.4f;
            Texture icon = EditorGUIUtility.IconContent(linked ? "Linked" : "Unlinked").image;
            return DrawActionButton(rect, string.Empty, tooltip, icon, EditorStyles.miniButton, iconColor);
        }

        private static bool DrawActionButton(Rect rect, string label, string tooltip, Texture icon, GUIStyle style, Color iconColor)
        {
            bool clicked = ButtonWithTooltip(rect, new GUIContent(label, tooltip), style);
            if (icon != null && Event.current.type == EventType.Repaint)
            {
                float iconX = string.IsNullOrEmpty(label) ? rect.center.x - 8f : rect.x + 7f;
                var iconRect = new Rect(iconX, rect.center.y - 8f, 16f, 16f);
                GUI.DrawTexture(iconRect, icon, ScaleMode.ScaleToFit, true, 0f, iconColor, 0f, 0f);
            }

            return clicked;
        }

        private static void AddModalityWarnings(SetupValidation validation, Interactable interactable,
            InteractionModality modality, SetupValidationGroup group, bool checkReceiver = true)
        {
            string label = ModalityLabel(modality);
            Object receiver = SimplifiedSetup.GetElement(interactable, modality);
            if (checkReceiver && !SimplifiedSetup.IsReceiverReady(receiver, requireGraphicRaycaster: false))
            {
                string what = modality switch
                {
                    InteractionModality.Grab => "a Grabbable",
                    InteractionModality.Ray => "a 3D Pointable Element",
                    _ => "a Pointable Canvas or Pointable Canvas Mesh",
                };
                string message = receiver == null
                    ? $"{label} needs {what}."
                    : $"Configure or replace '{receiver.name}' for {label}.";
                void DrawAssignment()
                {
                    Object dropped = DrawDropField("Assign", "Choose or drag in a component for this method.");
                    if (dropped == null)
                    {
                        return;
                    }
                    if (SimplifiedSetup.ResolveElement(dropped, modality) is Component element &&
                        InteractableSettings.IsSceneReference(interactable, element))
                    {
                        ApplySetupFixes(interactable, $"Assign {label} Element",
                            () => SimplifiedSetup.SetElement(interactable, modality, element));
                    }
                    else
                    {
                        Debug.LogWarning($"Choose an active component for {label} in the same scene.", dropped);
                    }
                }
                validation.Add(message, MessageType.Error, drawDetails: DrawAssignment, group: group);
            }

            if (modality == InteractionModality.Poke && SimplifiedSetup.HasAssignedPokeCanvas(interactable) &&
                !SimplifiedSetup.HasUsablePokeSurface(interactable))
            {
                RectTransform panel = SimplifiedSetup.GetFlatPokePanel(interactable);
                void DrawSurfaceAssignment() => DrawSurfaceField(validation, "PokePatch", "Assign Patch",
                    "Choose or drag in a surface patch for Poke.", typeof(ISurfacePatch),
                    surface => InteractableSettings.AssignSurface(interactable, surface, PointingMethods.Poke));
                void DrawGenerateSurface()
                {
                    if (DrawValidationButton("Generate", "Reuse a Poke patch or generate one that fits this flat UI panel."))
                    {
                        ApplySetupFixes(interactable, "Generate Poke Surface",
                            new Func<GameObject>[] { () => SimplifiedSetup.GeneratePokeSurface(interactable) });
                    }
                }
                validation.Add("Poke needs a surface patch.", MessageType.Error,
                    panel != null ? DrawGenerateSurface : null, DrawSurfaceAssignment, group);
            }

            AddCandidateChoice(validation, interactable, modality, false, group);
            if (modality == InteractionModality.Poke)
            {
                AddCandidateChoice(validation, interactable, modality, true, group);
            }
        }

        private static void AddScreenSpaceCanvasWarning(SetupValidation validation, Interactable interactable, Canvas canvas,
            SetupValidationGroup group, params InteractionModality[] modalities)
        {
            string label = modalities.Length == 1 ? ModalityLabel(modalities[0]) : "Pointing";
            void AssignCanvas(Canvas target)
            {
                if (target != canvas)
                {
                    PointingMethods methods = CanvasAssignmentMethods(interactable, modalities);
                    SimplifiedSetup.ReplacePointingCanvas(interactable, canvas, target, methods);
                    SimplifiedSetup.ReplacePointingCanvas(interactable, null, target, methods);
                    return;
                }
                foreach (InteractionModality modality in modalities)
                {
                    SimplifiedSetup.SetPointingCanvas(interactable, modality, target);
                }
            }
            void DrawSwitchCanvas()
            {
                void ConvertCanvas()
                {
                    Undo.RecordObject(canvas, "Switch to World Space");
                    canvas.renderMode = RenderMode.WorldSpace;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(canvas);
                    AssignCanvas(canvas);
                }
                if (DrawValidationButton("Switch to World Space"))
                {
                    ApplySetupFixes(interactable, "Switch to World Space", ConvertCanvas);
                }
            }

            validation.Add($"'{canvas.name}' needs World Space for {label}.", MessageType.Warning,
                DrawSwitchCanvas, () => DrawCanvasAssignment(interactable, "Use Another Canvas", AssignCanvas,
                    requireWorldSpace: true), group);
        }

        private static void AddCanvasAssignmentWarning(SetupValidation validation, Interactable interactable,
            SetupValidationGroup group, params InteractionModality[] modalities)
        {
            string label = modalities.Length == 1 ? ModalityLabel(modalities[0]) : "UI Pointing";
            void DrawGenerateCanvas()
            {
                const string action = "Generate Canvas";
                if (DrawValidationButton(action, "Create a World Space Canvas for the selected pointing methods."))
                {
                    ApplySetupFixes(interactable, action,
                        new Func<GameObject>[] { () => SimplifiedSetup.GeneratePointingCanvas(interactable, modalities) });
                }
            }

            bool canGenerate = !EditorUtility.IsPersistent(interactable) && interactable.gameObject.scene.isLoaded &&
                !EditorApplication.isPlayingOrWillChangePlaymode;
            validation.Add($"Assign a Canvas to use {label}.", MessageType.Error,
                canGenerate ? DrawGenerateCanvas : null,
                drawDetails: () => DrawCanvasAssignment(interactable, "Target Canvas",
                    canvas => SimplifiedSetup.ReplacePointingCanvas(interactable, null, canvas,
                        CanvasAssignmentMethods(interactable, modalities)), requireWorldSpace: false), group: group);
        }

        private static PointingMethods CanvasAssignmentMethods(Interactable interactable, InteractionModality[] modalities)
        {
            PointingMethods selected = SimplifiedSetup.GetPointingSelection(interactable, InteractionModality.CanvasRay);
            PointingMethods methods = modalities.Contains(InteractionModality.Poke) ? PointingMethods.Poke : PointingMethods.None;
            if (modalities.Contains(InteractionModality.CanvasRay))
            {
                methods |= selected & PointingMethods.RayAndGaze;
            }
            return methods;
        }

        private static void DrawCanvasAssignment(Interactable interactable, string label, Action<Canvas> assign,
            bool requireWorldSpace)
        {
            var canvas = EditorGUILayout.ObjectField(label, null, typeof(Canvas), true) as Canvas;
            if (canvas != null && InteractableSettings.IsAssignableCanvas(interactable, canvas, requireWorldSpace))
            {
                string undoName = requireWorldSpace ? "Assign World Space Canvas" : "Assign Target Canvas";
                ApplySetupFixes(interactable, undoName, () => assign(canvas));
            }
        }

        private static bool ButtonWithTooltip(Rect rect, GUIContent content, GUIStyle style)
        {
            bool clicked = GUI.Button(rect, content, style);
            if (!GUI.enabled && Event.current.type == EventType.Repaint && rect.Contains(Event.current.mousePosition))
            {
                GUI.Label(rect, new GUIContent(string.Empty, content.tooltip), GUIStyle.none);
            }
            return clicked;
        }

        private static Object DrawDropField(string label, string tooltip)
        {
            using var row = new EditorGUILayout.HorizontalScope();
            GUILayout.Space(SetupIndent);
            return EditorGUILayout.ObjectField(new GUIContent(label, tooltip), null, typeof(Object), true);
        }

        /// <summary>
        /// Lists every candidate when the editor connected the first of several, with a button to
        /// switch to each of the others.
        /// </summary>
        private static bool TryGetCandidateChoice(Interactable interactable, InteractionModality modality, bool surface,
            out List<Object> candidates, out Object current)
        {
            candidates = null;
            current = null;
            if (!SimplifiedSetup.WasAutoPicked(interactable, modality, surface))
            {
                return false;
            }

            candidates = surface
                ? SimplifiedSetup.FindSurfaceCandidates(interactable)
                : SimplifiedSetup.FindElementCandidates(interactable, modality);
            current = surface
                ? SimplifiedSetup.GetSurfacePatch(interactable) as Object
                : SimplifiedSetup.GetElement(interactable, modality);
            return candidates.Count >= 2 && current != null;
        }

        private static void AddCandidateChoice(SetupValidation validation, Interactable interactable,
            InteractionModality modality, bool surface, SetupValidationGroup group)
        {
            if (!TryGetCandidateChoice(interactable, modality, surface, out List<Object> candidates, out Object current))
            {
                return;
            }

            string kind = surface ? "surfaces" : modality == InteractionModality.Grab ? "Grabbables" : "pointable elements";
            void DrawDismiss()
            {
                if (DrawValidationButton("×", "Keep the current choice and dismiss this message."))
                {
                    SimplifiedSetup.DismissAutoPick(interactable, modality, surface);
                    GUIUtility.ExitGUI();
                }
            }

            void DrawChoices()
            {
                foreach (Object candidate in candidates)
                {
                    using var row = new EditorGUILayout.HorizontalScope();
                    GUILayout.Space(SetupIndent);
                    var candidateContent = new GUIContent($"{candidate.name} ({candidate.GetType().Name})",
                        "Highlight this candidate in Unity.");
                    if (GUILayout.Button(candidateContent, Styles.detectableLink, GUILayout.ExpandWidth(true)))
                    {
                        EditorGUIUtility.PingObject(candidate);
                    }
                    if (candidate == current)
                    {
                        GUILayout.Label("Connected", EditorStyles.miniLabel, GUILayout.ExpandWidth(false));
                    }
                    else if (DrawValidationButton("Use", $"Use this candidate for {ModalityLabel(modality)}."))
                    {
                        ApplySetupFixes(interactable, $"Use {candidate.name} for {ModalityLabel(modality)}", () =>
                        {
                            if (surface)
                            {
                                SimplifiedSetup.SetSurface(interactable, candidate);
                            }
                            else
                            {
                                SimplifiedSetup.SetElement(interactable, modality, candidate);
                            }
                            SimplifiedSetup.DismissAutoPick(interactable, modality, surface);
                        });
                    }
                }
            }
            validation.Add($"Found {candidates.Count} {kind}. Using '{current.name}'.", MessageType.Warning,
                DrawDismiss, DrawChoices, group);
        }

        private static void AddMissingColliderWarning(SetupValidation validation, Interactable interactable,
            List<GameObject> unlinked, SetupValidationGroup group = SetupValidationGroup.Shared)
        {
            if (unlinked.Count == 0)
            {
                validation.Add("No linked colliders.", MessageType.Error, () => DrawGenerateColliderButton(interactable),
                    group: group);
                return;
            }

            void DrawColliderChoices()
            {
                var colliders = new List<Collider>();
                foreach (GameObject candidate in unlinked)
                {
                    colliders.Clear();
                    Rigidbody rigidbody = GetLinkGroup(candidate, colliders);
                    DrawLinkRow(interactable, candidate, rigidbody, colliders);
                }
            }
            validation.Add("No linked colliders. Choose one to link.", MessageType.Error, drawDetails: DrawColliderChoices,
                group: group);
        }

        /// <summary>
        /// Collects the colliders an InteractableRef on <paramref name="source"/> links: those
        /// attached to its Rigidbody, which is returned, or else those on the GameObject itself.
        /// </summary>
        internal static Rigidbody GetLinkGroup(GameObject source, List<Collider> colliders)
        {
            if (source.TryGetComponent(out Rigidbody rigidbody))
            {
                InteractableDetectionUtils.GetRigidbodyColliders(rigidbody, colliders);
                return rigidbody;
            }

            InteractableDetectionUtils.GetCollidersOnObject(source, colliders);
            return null;
        }

        /// <summary>
        /// Draws a selectable label for one link source with a button on the right. A Rigidbody,
        /// or a GameObject with several colliders, gets a foldout listing those colliders; they
        /// are informational, as they link together.
        /// </summary>
        private static void DrawLinkRow(Interactable interactable, GameObject source, Rigidbody rigidbody, List<Collider> colliders)
        {
            int indentLevel = EditorGUI.indentLevel;
            Rect row = EditorGUI.IndentedRect(EditorGUILayout.GetControlRect());
            EditorGUI.indentLevel = 0;
            try
            {
                Rect buttonRect = new Rect(row.xMax - LinkButtonWidth, row.y, LinkButtonWidth, row.height);
                Rect labelRect = new Rect(row.x + FoldoutArrowWidth, row.y,
                    row.width - FoldoutArrowWidth - LinkButtonWidth - 4f, row.height);

                bool expanded = false;
                if (rigidbody != null || colliders.Count > 1)
                {
                    string key = "Meta.XR.Interaction.InteractableEditor.LinkGroup." +
                        GlobalObjectId.GetGlobalObjectIdSlow(source);
                    Rect arrowRect = new Rect(row.x, row.y, FoldoutArrowWidth, row.height);
                    expanded = EditorGUI.Foldout(arrowRect, SessionState.GetBool(key, false), GUIContent.none, true);
                    SessionState.SetBool(key, expanded);
                }

                if (GUI.Button(labelRect, GetLinkGroupLabel(source, rigidbody, colliders),
                    Styles.detectableLink))
                {
                    Selection.activeGameObject = source;
                }

                string tooltip = rigidbody != null
                    ? $"Add an InteractableRef to '{source.name}', linking every collider attached to its Rigidbody."
                    : $"Add an InteractableRef to '{source.name}', linking the colliders on it.";
                if (ButtonWithTooltip(buttonRect, new GUIContent("+", tooltip), EditorStyles.miniButton))
                {
                    ApplySetupFixes(interactable, $"Link '{source.name}' to Interactable",
                        new Func<GameObject>[] { () => LinkColliders(interactable, new[] { source }) });
                }

                if (expanded)
                {
                    float childX = labelRect.xMin + FoldoutArrowWidth;
                    if (colliders.Count == 0)
                    {
                        Rect emptyRect = EditorGUILayout.GetControlRect();
                        emptyRect.xMin = childX;
                        GUI.Label(emptyRect, "No attached colliders", EditorStyles.miniLabel);
                    }
                    foreach (Collider collider in colliders)
                    {
                        Rect childRect = EditorGUILayout.GetControlRect();
                        childRect.xMin = childX;
                        if (GUI.Button(childRect, $"{collider.GetType().Name} on '{collider.gameObject.name}'",
                            Styles.detectableLink))
                        {
                            Selection.activeGameObject = collider.gameObject;
                        }
                    }
                }
            }
            finally
            {
                EditorGUI.indentLevel = indentLevel;
            }
        }

        internal static string GetLinkGroupLabel(GameObject source, Rigidbody rigidbody, List<Collider> colliders)
        {
            return rigidbody != null
                ? $"Rigidbody on '{source.name}' ({colliders.Count} {(colliders.Count == 1 ? "collider" : "colliders")})"
                : colliders.Count == 1 ? $"{colliders[0].GetType().Name} on '{source.name}'"
                : colliders.Count > 1 ? $"{colliders.Count} Colliders on '{source.name}'"
                : $"InteractableRef on '{source.name}' (no colliders)";
        }

        private static void DrawGenerateColliderButton(Interactable interactable)
        {
            var generation = GetColliderGeneration(interactable);
            if (!DrawValidationButton("Generate", generation.Label))
            {
                return;
            }

            ApplySetupFixes(interactable, generation.Label, new[] { generation.Apply });
        }

        private static (string Label, Func<GameObject> Apply) GetColliderGeneration(Interactable interactable)
        {
            Rigidbody rigidbody = interactable.GetComponentInParent<Rigidbody>();
            if (rigidbody == null)
            {
                rigidbody = interactable.GetComponentInChildren<Rigidbody>();
            }
            string label = rigidbody != null
                ? $"Generate Collider and Link Rigidbody '{rigidbody.gameObject.name}'"
                : "Generate Collider and Link to Interactable";
            return (label, () => GenerateAndLinkCollider(interactable, rigidbody));
        }

        private static GameObject GenerateAndLinkCollider(Interactable interactable, Rigidbody rigidbody)
        {
            Collider generated = GenerateCollider(rigidbody != null ? rigidbody.gameObject : interactable.gameObject);
            if (rigidbody != null)
            {
                SimplifiedSetup.AddColliderLink(rigidbody.gameObject, interactable);
            }
            else if (generated != null)
            {
                SimplifiedSetup.AddColliderLink(generated.gameObject, interactable);
            }
            return generated != null ? generated.gameObject : null;
        }

        /// <returns>The first linked source worth pinging.</returns>
        internal static GameObject LinkColliders(Interactable interactable, IReadOnlyList<GameObject> sources)
        {
            foreach (GameObject source in sources)
            {
                SimplifiedSetup.AddColliderLink(source, interactable);
            }
            return sources.FirstOrDefault(source => IsSetupPingTarget(interactable, source));
        }

        private static Collider GenerateCollider(GameObject root)
        {
            GameObject colGO = new GameObject("Interactable Detection Volume");
            Undo.RegisterCreatedObjectUndo(colGO, "Create Interactable Detection Volume");
            colGO.transform.SetParent(root.transform, false);
            Oculus.Interaction.Editor.QuickActions.Utils.GenerateCollider(root, colGO);
            return colGO.GetComponent<Collider>();
        }

        /// <summary>
        /// Updates visibility of the components managed by the simplified editor.
        /// </summary>
        internal static void RefreshHideFlags(Interactable interactable)
        {
            if (interactable == null)
            {
                return;
            }

            bool hideSetupComponents = ShowSimplifiedEditor;
            foreach (MonoBehaviour component in interactable.GetComponents<MonoBehaviour>())
            {
                if (component != null &&
                    (component is PointableElement or PointableElementConnection or InteractableElementConnection or
                        GrabbingRuleProvider or HandGrabPoseGroup or HandGrabVisualAlignmentProvider or
                        InteractableMovementProvider or PokeSetup or SurfaceConfig ||
                    (component is PointableUnityEventWrapper wrapper && SimplifiedSetup.Is3DPointingEventWrapper(wrapper))))
                {
                    SetHiddenInInspector(component, hideSetupComponents);
                }
            }
        }

        private static void SetHiddenInInspector(Component component, bool hidden)
        {
            HideFlags flags = component.hideFlags;
            HideFlags updatedFlags = hidden ? flags | HideFlags.HideInInspector : flags & ~HideFlags.HideInInspector;
            if (updatedFlags != flags)
            {
                component.hideFlags = updatedFlags;
            }
        }

        private void OnEnable() => RefreshHideFlags(Interactable);

        private void OnDisable() => _settings.Dispose();

        public override bool RequiresConstantRepaint() => _settings.InterfaceFields.HasPending;

    }
}
