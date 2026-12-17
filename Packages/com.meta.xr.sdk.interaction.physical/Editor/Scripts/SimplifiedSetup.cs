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
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Meta.XR.Interaction.Editor
{
    internal enum InteractionModality
    {
        Grab,
        Poke,
        Ray,
        CanvasRay,
    }

    [Flags]
    internal enum GrabMethods
    {
        None = 0,
        Distance = 1,
        Near = 2,
        Gaze = 4,
        All = Distance | Near | Gaze,
    }

    [Flags]
    internal enum PointingMethods
    {
        None = 0,
        Ray = 1,
        Gaze = 2,
        Poke = 4,
        RayAndGaze = Ray | Gaze,
        All = Poke | RayAndGaze,
    }

    /// <summary>
    /// Reads and writes the receiver entries and setup components behind the simplified inspector.
    /// </summary>
    internal static class SimplifiedSetup
    {
        private const string KeyPrefix = "Meta.XR.Interaction.Simplified.";
        private const string TagFolder = "Packages/com.meta.xr.sdk.interaction.physical/Runtime/InteractionTags/";
        private const string SpotlightMaterialPath = "Packages/com.meta.xr.sdk.interaction/Runtime/Materials/GazeHover3D.mat";

        private const string ElementPath = "_element";
        private const string ModePath = "_filter._mode";
        private const string CustomFilterPath = "_filter._customFilter";
        private const string RequiredPath = "_filter._tagFilter._requiredTags._tags";
        private const string RequiredMatchPath = "_filter._tagFilter._requiredMatch";
        private const string ExcludedPath = "_filter._tagFilter._excludedTags._tags";
        private const string ExcludedMatchPath = "_filter._tagFilter._excludedMatch";

        #region Tags

        private static readonly Dictionary<string, InteractionTag> _tags = new();

        private static InteractionTag Tag(string name)
        {
            if (_tags.TryGetValue(name, out var tag) && tag != null)
            {
                return tag;
            }

            tag = AssetDatabase.LoadAssetAtPath<InteractionTag>(TagFolder + name + ".asset");
            if (tag == null)
            {
                tag = AssetDatabase.FindAssets($"{name} t:{nameof(InteractionTag)}")
                    .Select(guid => AssetDatabase.LoadAssetAtPath<InteractionTag>(AssetDatabase.GUIDToAssetPath(guid)))
                    .FirstOrDefault(candidate => candidate != null && candidate.name == name);
            }
            if (tag == null)
            {
                Debug.LogError($"Interaction tag '{name}' was not found.");
            }

            _tags[name] = tag;
            return tag;
        }

        private static InteractionTag NearGrab => Tag("NearGrab");
        private static InteractionTag DistanceGrab => Tag("DistanceGrab");
        private static InteractionTag GazeGrab => Tag("GazeGrab");
        private static InteractionTag Poke => Tag("Poke");
        private static InteractionTag RayPointing => Tag("RayPointing");
        private static InteractionTag GazePointing => Tag("GazePointing");

        #endregion

        #region Component types

        private static readonly Type[] GrabComponentTypes =
        {
            typeof(GrabbingRuleProvider), typeof(HandGrabPoseGroup), typeof(HandGrabVisualAlignmentProvider),
            typeof(InteractableMovementProvider),
        };
        private static readonly Type[] PokeComponentTypes = { typeof(PokeSetup) };

        /// <summary>
        /// The optional components each modality's Settings window offers, removed with the modality.
        /// </summary>
        public static IReadOnlyList<Type> GetComponentTypes(InteractionModality modality) =>
            modality switch
            {
                InteractionModality.Grab => GrabComponentTypes,
                InteractionModality.Poke => PokeComponentTypes,
                _ => Array.Empty<Type>(),
            };

        public static PointableElementConnection GetConnection(Interactable interactable) =>
            interactable.GetComponent<PointableElementConnection>();

        #endregion

        #region Reading

        private struct Entry
        {
            public Object Element;
            public InteractionFilterMode Mode;
            public InteractionTagMatch RequiredMatch;
            public InteractionTagMatch ExcludedMatch;
            public List<InteractionTag> Required;
            public List<InteractionTag> Excluded;
        }

        private static List<Entry> ReadEntries(PointableElementConnection connection)
        {
            var entries = new List<Entry>();
            if (connection == null)
            {
                return entries;
            }

            SerializedProperty list = new SerializedObject(connection).FindProperty("_pointableElements");
            for (int i = 0; i < list.arraySize; i++)
            {
                SerializedProperty entry = list.GetArrayElementAtIndex(i);
                entries.Add(new Entry
                {
                    Element = entry.FindPropertyRelative(ElementPath).objectReferenceValue,
                    Mode = (InteractionFilterMode)entry.FindPropertyRelative(ModePath).enumValueIndex,
                    RequiredMatch = (InteractionTagMatch)entry.FindPropertyRelative(RequiredMatchPath).enumValueIndex,
                    ExcludedMatch = (InteractionTagMatch)entry.FindPropertyRelative(ExcludedMatchPath).enumValueIndex,
                    Required = ReadTags(entry.FindPropertyRelative(RequiredPath)),
                    Excluded = ReadTags(entry.FindPropertyRelative(ExcludedPath)),
                });
            }
            return entries;
        }

        private static List<InteractionTag> ReadTags(SerializedProperty tags)
        {
            var result = new List<InteractionTag>();
            for (int i = 0; i < tags.arraySize; i++)
            {
                if (tags.GetArrayElementAtIndex(i).objectReferenceValue is InteractionTag tag)
                {
                    result.Add(tag);
                }
            }
            return result;
        }

        private static bool IsGrabTag(InteractionTag tag) => tag == NearGrab || tag == DistanceGrab || tag == GazeGrab;

        private static bool IsDistancePointingTag(InteractionTag tag) => tag == RayPointing || tag == GazePointing;

        private static bool IsPointingTag(InteractionTag tag) => tag == Poke || IsDistancePointingTag(tag);

        private static bool IsGrabEntry(Entry entry) =>
            entry.Element is Grabbable || (entry.Element == null && entry.Required.Any(IsGrabTag));

        private static bool IsPointingEntry(Entry entry) => !IsGrabEntry(entry);

        private static bool IsTaggedFor(Entry entry, InteractionModality modality) =>
            entry.Mode == InteractionFilterMode.Tags && (modality switch
            {
                InteractionModality.Grab => IsGrabEntry(entry) && entry.Required.Any(IsGrabTag),
                InteractionModality.Poke => IsPointingEntry(entry) && entry.Required.Contains(Poke) &&
                    (entry.Element == null || AcceptsReceiver(modality, entry.Element)),
                _ => IsPointingEntry(entry) && entry.Required.Any(IsDistancePointingTag) &&
                    (entry.Element == null
                        ? modality == (entry.Required.Contains(Poke) ? InteractionModality.CanvasRay : InteractionModality.Ray)
                        : AcceptsReceiver(modality, entry.Element)),
            });

        public static bool HasSetup(Interactable interactable, InteractionModality modality) =>
            ReadEntries(GetConnection(interactable)).Any(entry => IsTaggedFor(entry, modality));

        private static bool HasCategory(Entry entry, InteractionModality category) =>
            IsTaggedFor(entry, category) || (category == InteractionModality.CanvasRay && IsTaggedFor(entry, InteractionModality.Poke));

        public static InteractionModality? GetSetupCategory(Interactable interactable, out bool hasConflict)
        {
            List<Entry> entries = ReadEntries(GetConnection(interactable));
            bool grab = entries.Any(entry => HasCategory(entry, InteractionModality.Grab));
            bool pointing3D = entries.Any(entry => HasCategory(entry, InteractionModality.Ray));
            bool pointingUI = entries.Any(entry => HasCategory(entry, InteractionModality.CanvasRay));
            hasConflict = (grab && (pointing3D || pointingUI)) || (pointing3D && pointingUI);
            if (hasConflict)
            {
                return null;
            }
            if (grab)
            {
                return InteractionModality.Grab;
            }
            return pointingUI ? InteractionModality.CanvasRay : pointing3D ? InteractionModality.Ray : null;
        }

        // The legacy bridge subscribes directly to the receiver, including on entries whose filter
        // rejects every interactor. Keep a real receiver on unresolved Pointing entries.
        private static bool IsPendingReceiver(Entry entry) =>
            entry.Element is PointableElement pointable && pointable != null && !pointable.enabled &&
            (pointable.GetType() == typeof(PointableElement) || (pointable is PointableCanvas canvas && canvas.Canvas == null)) &&
            entry.ExcludedMatch == InteractionTagMatch.Any &&
            entry.Excluded.Contains(Poke) && entry.Excluded.Contains(RayPointing) && entry.Excluded.Contains(GazePointing);

        private static Object Receiver(Entry entry) => IsPendingReceiver(entry) ? null : entry.Element;

        private static bool IsCanvasPointable(Object element) => element is PointableCanvas or PointableCanvasMesh;

        private static PointableElement GetCanvasReceiver(Object element)
        {
            if (element != null && IsCanvasPointable(element))
            {
                return (PointableElement)element;
            }
            return element != null && element is PointableElement and not Grabbable &&
                GetReference<PointableElement>(element, "_forwardElement") is PointableElement forward &&
                forward != null && IsCanvasPointable(forward) ? forward : null;
        }

        private static bool AcceptsReceiver(InteractionModality modality, Object element) => modality switch
        {
            InteractionModality.Grab => element is Grabbable,
            InteractionModality.Poke => IsCanvasPointable(element),
            InteractionModality.CanvasRay => GetCanvasReceiver(element) != null,
            _ => element is IPointableElement and not Grabbable && GetCanvasReceiver(element) == null,
        };

        private static bool Is3DPointingReceiver(Object element) =>
            element != null && element is PointableElement && AcceptsReceiver(InteractionModality.Ray, element);

        public static bool NeedsReceiver(Interactable interactable, InteractionModality modality) =>
            !ReadEntries(GetConnection(interactable)).Any(entry =>
                IsTaggedFor(entry, modality) && Receiver(entry) != null);

        public static GrabMethods GetGrabMethods(Interactable interactable)
        {
            GrabMethods methods = GrabMethods.None;
            foreach (Entry entry in ReadEntries(GetConnection(interactable)).Where(entry => IsTaggedFor(entry, InteractionModality.Grab)))
            {
                methods |= GetGrabMethods(entry);
            }
            return methods;
        }

        private static GrabMethods GetGrabMethods(Entry entry)
        {
            InteractionTagFilter filter = GetTagFilter(entry);
            GrabMethods methods = GrabMethods.None;
            if (filter.Passes(new InteractionTagList(NearGrab)))
            {
                methods |= GrabMethods.Near;
            }
            if (filter.Passes(new InteractionTagList(DistanceGrab)))
            {
                methods |= GrabMethods.Distance;
            }
            if (filter.Passes(new InteractionTagList(GazeGrab)))
            {
                methods |= GrabMethods.Gaze;
            }
            return methods;
        }

        private static PointingMethods GetPointingMethods(Entry entry)
        {
            InteractionTagFilter filter = GetTagFilter(entry);
            PointingMethods methods = PointingMethods.None;
            if (filter.Passes(new InteractionTagList(RayPointing)))
            {
                methods |= PointingMethods.Ray;
            }
            if (filter.Passes(new InteractionTagList(GazePointing)))
            {
                methods |= PointingMethods.Gaze;
            }
            return methods;
        }

        /// <summary>The element connected for a modality, or null.</summary>
        public static Object GetElement(Interactable interactable, InteractionModality modality)
        {
            List<Entry> entries = ReadEntries(GetConnection(interactable));
            return entries.Where(entry => IsTaggedFor(entry, modality)).Select(Receiver)
                .FirstOrDefault(element => element != null);
        }

        public static ISurfacePatch GetSurfacePatch(Interactable interactable) =>
            interactable.TryGetComponent(out PokeSetup pokeSetup) ? pokeSetup.SurfacePatch : null;

        public static IEnumerable<(PointingMethods Methods, Component Element)> GetConnectedPointingElements(
            Interactable interactable)
        {
            foreach (Entry entry in ReadEntries(GetConnection(interactable)))
            {
                bool poke = IsTaggedFor(entry, InteractionModality.Poke);
                bool distance = IsTaggedFor(entry, InteractionModality.Ray) || IsTaggedFor(entry, InteractionModality.CanvasRay);
                if ((poke || distance) && Receiver(entry) is Component element && element != null)
                {
                    PointingMethods methods = poke ? PointingMethods.Poke : PointingMethods.None;
                    if (distance)
                    {
                        methods |= GetPointingMethods(entry);
                    }
                    yield return (methods, GetCanvasReceiver(element) is PointableElement canvasReceiver ? canvasReceiver : element);
                }
            }
        }

        public static IEnumerable<(PointableElement Receiver, PointableUnityEventWrapper Wrapper)> Get3DPointingEvents(
            Interactable interactable)
        {
            var receivers = GetConnectedPointingElements(interactable)
                .Where(connection => (connection.Methods & PointingMethods.RayAndGaze) != PointingMethods.None &&
                    Is3DPointingReceiver(connection.Element) && IsReceiverReady(connection.Element))
                .Select(connection => (PointableElement)connection.Element)
                .Distinct();
            var localWrappers = interactable.GetComponents<PointableUnityEventWrapper>();
            foreach (PointableElement receiver in receivers)
            {
                PointableUnityEventWrapper wrapper = FindPointingEventWrapper(localWrappers, receiver);
                if (wrapper == null && receiver.gameObject != interactable.gameObject)
                {
                    wrapper = FindPointingEventWrapper(receiver.GetComponents<PointableUnityEventWrapper>(), receiver);
                }
                yield return (receiver, wrapper);
            }
        }

        private static PointableUnityEventWrapper FindPointingEventWrapper(
            PointableUnityEventWrapper[] wrappers, PointableElement receiver) =>
            Array.Find(wrappers, wrapper => GetReference<PointableElement>(wrapper, "_pointable") == receiver);

        public static bool Is3DPointingEventWrapper(PointableUnityEventWrapper wrapper) =>
            Is3DPointingReceiver(GetReference<PointableElement>(wrapper, "_pointable"));

        private static bool Complete3DPointingEvents(Interactable interactable)
        {
            bool changed = false;
            foreach (var (receiver, wrapper) in Get3DPointingEvents(interactable))
            {
                if (wrapper == null)
                {
                    var added = Undo.AddComponent<PointableUnityEventWrapper>(interactable.gameObject);
                    SetReference(added, "_pointable", receiver);
                    changed = true;
                }
                else
                {
                    changed |= Enable(wrapper);
                }
            }
            return changed;
        }

        public static GrabMethods GetReadyGrabMethods(Interactable interactable)
        {
            PointableElementConnection connection = GetConnection(interactable);
            GrabMethods methods = GrabMethods.None;
            if (connection == null || !connection.isActiveAndEnabled)
            {
                return methods;
            }

            foreach (Entry entry in ReadEntries(connection))
            {
                if (!IsTaggedFor(entry, InteractionModality.Grab) || !IsReceiverReady(Receiver(entry)))
                {
                    continue;
                }

                methods |= GetGrabMethods(entry);
            }
            return methods;
        }

        public static PointingMethods GetReadyPointingMethods(Interactable interactable, InteractionModality category,
            bool hasCanvasModule)
        {
            PointableElementConnection connection = GetConnection(interactable);
            PointingMethods methods = PointingMethods.None;
            if (connection == null || !connection.isActiveAndEnabled)
            {
                return methods;
            }

            bool hasPokeSurface = HasUsablePokeSurface(interactable);
            bool hasBlockedGazeCanvas = false;
            foreach (Entry entry in ReadEntries(connection))
            {
                bool isPoke = category == InteractionModality.CanvasRay && IsTaggedFor(entry, InteractionModality.Poke);
                bool isDistance = IsTaggedFor(entry, category);
                if (!isPoke && !isDistance)
                {
                    continue;
                }
                Object receiver = Receiver(entry);
                PointingMethods distanceMethods = isDistance ? GetPointingMethods(entry) : PointingMethods.None;
                if (distanceMethods.HasFlag(PointingMethods.Gaze) && GetCanvasReceiver(receiver) is Component element &&
                    GetGazeTargetCanvas(element) is Canvas canvas && canvas != null &&
                    !HasUsableGazeCanvas(interactable, element))
                {
                    hasBlockedGazeCanvas = true;
                }
                if (!IsReceiverReady(receiver) || (category == InteractionModality.CanvasRay && !hasCanvasModule))
                {
                    continue;
                }

                if (isPoke && IsCanvasPointable(receiver) && hasPokeSurface &&
                    GetTagFilter(entry).Passes(new InteractionTagList(Poke)))
                {
                    methods |= PointingMethods.Poke;
                }
                methods |= distanceMethods;
            }
            return hasBlockedGazeCanvas ? methods & ~PointingMethods.Gaze : methods;
        }

        private static InteractionTagFilter GetTagFilter(Entry entry)
        {
            InteractionTag[] excluded = IsPendingReceiver(entry)
                ? entry.Excluded.Where(tag => !IsPointingTag(tag)).ToArray()
                : entry.Excluded.ToArray();
            return new InteractionTagFilter(new InteractionTagList(entry.Required.ToArray()), new InteractionTagList(excluded),
                entry.RequiredMatch, entry.ExcludedMatch);
        }

        public static bool HasUsablePokeSurface(Interactable interactable) =>
            interactable.TryGetComponent(out PokeSetup setup) && setup.isActiveAndEnabled &&
            IsUsablePokePatch(setup.SurfacePatch);

        private static bool IsUsablePokePatch(ISurfacePatch patch)
        {
            if (patch == null || !IsActiveIfBehaviour(patch))
            {
                return false;
            }

            ISurface backing = patch.BackingSurface;
            return backing != null && IsActiveIfBehaviour(backing);
        }

        private static bool IsActiveIfBehaviour(object component) =>
            component is not Behaviour behaviour || (behaviour != null && behaviour.isActiveAndEnabled);

        #endregion

        #region Collider links

        public static void AddColliderLink(GameObject source, Interactable interactable)
        {
            if (source == interactable.gameObject || source.GetComponents<InteractableRef>()
                .Any(link => link.isActiveAndEnabled && link.GetInteractable() == interactable))
            {
                return;
            }

            var link = Undo.AddComponent<InteractableRef>(source);
            SetReference(link, "_interactable", interactable);
        }

        public static void RemoveColliderLink(GameObject source, Interactable interactable)
        {
            if (source == interactable.gameObject)
            {
                return;
            }
            foreach (var link in source.GetComponents<InteractableRef>())
            {
                if (link.isActiveAndEnabled && link.GetInteractable() == interactable)
                {
                    Undo.DestroyObjectImmediate(link);
                }
            }
        }

        public static List<GameObject> GetLinkedColliderSources(Interactable interactable)
        {
            var links = new List<InteractableRef>();
            InteractableDetectionUtils.GetRegisteredRefs(interactable, links);
            List<GameObject> sources = links.Select(link => link.gameObject)
                .Where(source => source != interactable.gameObject).Distinct()
                .OrderBy(source => source.name, StringComparer.Ordinal).ToList();
            if (interactable.TryGetComponent(out Rigidbody _) ||
                interactable.GetComponents<Collider>().Any(collider => collider.enabled && collider.gameObject.activeInHierarchy))
            {
                sources.Insert(0, interactable.gameObject);
            }
            return sources;
        }

        public static GameObject GetColliderLinkSource(Collider collider) =>
            collider.attachedRigidbody != null ? collider.attachedRigidbody.gameObject : collider.gameObject;

        public static List<GameObject> FindUnlinkedColliderSources(Interactable interactable, IEnumerable<Collider> linkedColliders)
        {
            var linked = new HashSet<Collider>(linkedColliders);
            var hierarchy = new HashSet<Collider>(interactable.GetComponentsInParent<Collider>());
            hierarchy.UnionWith(interactable.GetComponentsInChildren<Collider>());

            var candidates = new HashSet<GameObject>();
            var owners = new HashSet<Interactable>();
            foreach (Collider collider in hierarchy)
            {
                if (!collider.enabled || linked.Contains(collider))
                {
                    continue;
                }
                owners.Clear();
                if (!InteractableDetectionUtils.ResolveColliderToInteractables(collider, owners))
                {
                    candidates.Add(GetColliderLinkSource(collider));
                }
            }
            return candidates.OrderBy(source => source.name, StringComparer.Ordinal).ToList();
        }

        #endregion

        #region Candidates

        public static List<Object> FindElementCandidates(Interactable interactable, InteractionModality modality)
        {
            if (modality == InteractionModality.Grab)
            {
                return interactable.GetComponentsInChildren<Grabbable>()
                    .Concat(GetParentComponents<Grabbable>(interactable))
                    .Where(element => element.gameObject.activeInHierarchy).Cast<Object>().ToList();
            }

            IEnumerable<PointableElement> elements = GetComponentCandidates<PointableElement>(interactable)
                .Where(element => element.gameObject.activeInHierarchy && AcceptsReceiver(modality, element));
            if (modality != InteractionModality.Ray && GetPointingTargets(interactable).Meshes.Length > 0)
            {
                elements = elements.Where(element => GetCanvasReceiver(element) is PointableCanvasMesh);
            }

            return elements.Where(element => GetCanvasReceiver(element) switch
            {
                PointableCanvas canvas => canvas.Canvas != null,
                PointableCanvasMesh mesh => GetReference<CanvasMesh>(mesh, "_canvasMesh") != null,
                _ => true,
            }).Cast<Object>().ToList();
        }

        private static IEnumerable<T> GetOwnedComponents<T>(Interactable interactable) where T : Component =>
            interactable.GetComponentsInChildren<T>()
                .Where(component => component != null && component.GetComponentInParent<Interactable>() == interactable);

        private static IEnumerable<T> GetParentComponents<T>(Component root, bool includeInactive = false)
            where T : Component =>
            root.GetComponentsInParent<T>(includeInactive)
                .Where(component => component != null && component.gameObject != root.gameObject);

        private static IEnumerable<T> GetComponentCandidates<T>(Interactable interactable) where T : Component =>
            GetOwnedComponents<T>(interactable).Concat(GetParentComponents<T>(interactable));

        private static (CanvasMesh[] Meshes, Canvas[] Canvases) GetPointingTargets(Interactable interactable)
        {
            CanvasMesh[] meshes = GetOwnedComponents<CanvasMesh>(interactable).ToArray();
            if (meshes.Length > 0)
            {
                return (meshes, Array.Empty<Canvas>());
            }

            Canvas[] canvases = GetOwnedComponents<Canvas>(interactable).ToArray();
            if (canvases.Length > 0)
            {
                return (meshes, canvases);
            }

            foreach (Transform parent in GetParentComponents<Transform>(interactable))
            {
                meshes = parent.GetComponents<CanvasMesh>();
                canvases = parent.GetComponents<Canvas>();
                if (meshes.Length > 0 || canvases.Length > 0)
                {
                    break;
                }
            }
            return (meshes, canvases);
        }

        public static List<Object> FindSurfaceCandidates(Interactable interactable) =>
            GetComponentCandidates<MonoBehaviour>(interactable)
                .Where(component => component is ISurfacePatch patch && IsUsablePokePatch(patch))
                .Concat(FindFittedPanelSurfaces(GetFlatPokePanel(interactable)))
                .Cast<Object>()
                .Distinct()
                .ToList();

        /// <summary>
        /// Resolves a dragged-in object to an element the modality accepts, or null.
        /// </summary>
        public static Object ResolveElement(Object dropped, InteractionModality modality)
        {
            if (dropped is GameObject go)
            {
                return go.GetComponents<PointableElement>().FirstOrDefault(element => AcceptsReceiver(modality, element));
            }
            return dropped is PointableElement && AcceptsReceiver(modality, dropped) ? dropped : null;
        }

        public static Object ResolveSurface(Object dropped)
        {
            if (dropped is GameObject go)
            {
                return go.GetComponents<MonoBehaviour>().FirstOrDefault(c => c is ISurfacePatch);
            }
            return dropped is ISurfacePatch ? dropped : null;
        }

        #endregion

        #region Pointing defaults

        private static PointableElement CreatePointingElement(Interactable interactable, InteractionModality modality)
        {
            if (modality == InteractionModality.Ray)
            {
                return Undo.AddComponent<PointableElement>(interactable.gameObject);
            }

            var (meshes, canvases) = GetPointingTargets(interactable);
            if (meshes.Length > 0)
            {
                return meshes.Length == 1 ? CreateMeshPointable(interactable, meshes[0]) : null;
            }

            if (canvases.Length > 0)
            {
                Canvas canvas = SelectCanvas(interactable, canvases);
                return canvas != null && canvas.isActiveAndEnabled && canvas.renderMode == RenderMode.WorldSpace
                    ? GetOrCreateCanvasPointable(interactable, canvas)
                    : null;
            }

            return null;
        }

        private static PointableCanvasMesh CreateMeshPointable(Interactable interactable, CanvasMesh mesh)
        {
            Canvas canvas = GetMeshCanvas(mesh);
            if (canvas == null)
            {
                return null;
            }

            PointableCanvas target = GetOrCreateCanvasPointable(interactable, canvas);
            var pointable = Undo.AddComponent<PointableCanvasMesh>(interactable.gameObject);
            SetReference(pointable, "_canvasMesh", mesh);
            SetReference(pointable, "_forwardElement", target);
            return pointable;
        }

        private static Canvas GetMeshCanvas(CanvasMesh mesh)
        {
            if (!mesh.isActiveAndEnabled || GetReference<MeshFilter>(mesh, "_meshFilter") == null)
            {
                return null;
            }

            var renderTexture = GetReference<CanvasRenderTexture>(mesh, "_canvasRenderTexture");
            return renderTexture != null ? GetReference<Canvas>(renderTexture, "_canvas") : null;
        }

        public static bool IsReceiverReady(Object receiver, bool requireGraphicRaycaster = true)
        {
            if (receiver == null || receiver is not IPointableElement || !IsActiveIfBehaviour(receiver))
            {
                return false;
            }

            return GetCanvasReceiver(receiver) switch
            {
                PointableCanvas pointable => pointable.isActiveAndEnabled &&
                    IsCanvasReady(pointable.Canvas, requireGraphicRaycaster) &&
                    pointable.Canvas.renderMode == RenderMode.WorldSpace,
                PointableCanvasMesh meshPointable => meshPointable.isActiveAndEnabled &&
                    GetReference<CanvasMesh>(meshPointable, "_canvasMesh") is CanvasMesh mesh &&
                    GetMeshCanvas(mesh) != null &&
                    GetReference<PointableCanvas>(meshPointable, "_forwardElement") is PointableCanvas canvas &&
                    canvas.isActiveAndEnabled && IsCanvasReady(canvas.Canvas, requireGraphicRaycaster),
                _ => true,
            };
        }

        private static bool IsCanvasReady(Canvas canvas, bool requireGraphicRaycaster) =>
            canvas != null && canvas.isActiveAndEnabled &&
            (!requireGraphicRaycaster || (canvas.TryGetComponent(out GraphicRaycaster raycaster) &&
                raycaster.isActiveAndEnabled));

        public static Canvas GetPointingTargetCanvas(Object element) => GetCanvasReceiver(element) switch
        {
            PointableCanvas pointable => pointable.Canvas,
            PointableCanvasMesh mesh => GetReference<PointableCanvas>(mesh, "_forwardElement")?.Canvas,
            _ => null,
        };

        public static bool HasAssignedPokeCanvas(Interactable interactable) =>
            GetElement(interactable, InteractionModality.Poke) is Component element && GetPointingTargetCanvas(element) != null;

        public static bool HasPokeCanvas(Interactable interactable)
        {
            if (HasAssignedPokeCanvas(interactable))
            {
                return true;
            }

            var (meshes, canvases) = GetPointingTargets(interactable);
            return canvases.Length > 0 || meshes.Any(mesh => GetMeshCanvas(mesh) != null);
        }

        private static PointableCanvas GetOrCreateCanvasPointable(Interactable interactable, Canvas canvas)
        {
            PointableCanvas pointable = GetOwnedComponents<PointableCanvas>(interactable)
                .Concat(canvas.GetComponents<PointableCanvas>())
                .Concat(GetParentComponents<PointableCanvas>(interactable))
                .FirstOrDefault(candidate => candidate.gameObject.activeInHierarchy && candidate.Canvas == canvas);
            if (pointable == null)
            {
                pointable = Undo.AddComponent<PointableCanvas>(interactable.gameObject);
                SetReference(pointable, "_canvas", canvas);
            }
            return pointable;
        }

        private static void CompleteCanvasMeshWiring(Interactable interactable, Object element)
        {
            if (element is PointableCanvasMesh meshPointable &&
                GetReference<Object>(meshPointable, "_forwardElement") == null &&
                GetReference<CanvasMesh>(meshPointable, "_canvasMesh") is CanvasMesh mesh &&
                GetMeshCanvas(mesh) is Canvas canvas)
            {
                SetReference(meshPointable, "_forwardElement", GetOrCreateCanvasPointable(interactable, canvas));
            }
        }

        public static Canvas GetScreenSpaceCanvas(Interactable interactable, InteractionModality modality)
        {
            PointableElement element = GetCanvasReceiver(GetElement(interactable, modality));
            if (element != null && element is not PointableCanvas)
            {
                return null;
            }

            Canvas canvas = GetFlatCanvas(interactable, element);
            return canvas != null && canvas.renderMode != RenderMode.WorldSpace ? canvas : null;
        }

        public static void SetPointingCanvas(Interactable interactable, InteractionModality modality, Canvas canvas)
        {
            PointableCanvas pointable = GetElement(interactable, modality) is PointableCanvas current && current.Canvas == canvas
                ? current : GetOrCreateCanvasPointable(interactable, canvas);
            SetElement(interactable, modality, pointable);
            if (modality == InteractionModality.Poke)
            {
                CompletePokeSurface(interactable);
            }
        }

        public static GameObject ReplacePointingCanvas(Interactable interactable, Canvas previous, Canvas canvas,
            PointingMethods methods)
        {
            PointableElementConnection connection = GetConnection(interactable);
            List<Entry> entries = ReadEntries(connection);
            PointingMethods changedMethods = PointingMethods.None;
            var affected = new List<int>();
            for (int i = 0; i < entries.Count; i++)
            {
                Entry entry = entries[i];
                if (GetPointingTargetCanvas(entry.Element) != previous)
                {
                    continue;
                }

                PointingMethods entryMethods = IsTaggedFor(entry, InteractionModality.Poke) ? PointingMethods.Poke : PointingMethods.None;
                if (IsTaggedFor(entry, InteractionModality.CanvasRay))
                {
                    entryMethods |= GetPointingMethods(entry);
                }
                if ((entryMethods & methods) != PointingMethods.None)
                {
                    affected.Add(i);
                    changedMethods |= entryMethods;
                }
            }
            if (affected.Count == 0)
            {
                return null;
            }

            CanvasMesh mesh = null;
            if (canvas.renderMode != RenderMode.WorldSpace ||
                affected.Any(i => GetCanvasReceiver(entries[i].Element) is PointableCanvasMesh))
            {
                CanvasMesh[] candidates = GetComponentCandidates<CanvasMesh>(interactable)
                    .Where(candidate => GetMeshCanvas(candidate) == canvas).Distinct().ToArray();
                if (candidates.Length == 1)
                {
                    mesh = candidates[0];
                }
            }
            PointableElement receiver = mesh == null ? GetOrCreateCanvasPointable(interactable, canvas) :
                (PointableElement)GetComponentCandidates<PointableCanvasMesh>(interactable)
                    .FirstOrDefault(candidate => candidate.gameObject.activeInHierarchy && GetGazeCanvasMesh(candidate) == mesh)
                ?? CreateMeshPointable(interactable, mesh);
            if (receiver == null)
            {
                return null;
            }

            using var serialized = new SerializedObject(connection);
            SerializedProperty list = serialized.FindProperty("_pointableElements");
            foreach (int i in affected)
            {
                Entry entry = entries[i];
                SerializedProperty property = list.GetArrayElementAtIndex(i);
                property.FindPropertyRelative(ElementPath).objectReferenceValue = receiver;
                if (IsPendingReceiver(entry))
                {
                    WriteTags(property.FindPropertyRelative(ExcludedPath), entry.Excluded.Where(tag => !IsPointingTag(tag)).ToList());
                }
            }
            serialized.ApplyModifiedProperties();
            EnableReceiver(receiver);

            bool setPoke = changedMethods.HasFlag(PointingMethods.Poke);
            PointingMethods distanceMethods = changedMethods & PointingMethods.RayAndGaze;
            bool setDistance = distanceMethods != PointingMethods.None &&
                (distanceMethods.HasFlag(PointingMethods.Gaze) ||
                    !GetPointingSelection(interactable, InteractionModality.CanvasRay).HasFlag(PointingMethods.Gaze));
            Object currentDistanceSurface = previous == null ? GetPointingSurface(interactable) : null;
            Object retainedDistanceSurface = IsUsableGazeSurface(currentDistanceSurface) ? currentDistanceSurface : null;
            Object currentPokeSurface = previous == null ? GetSurfacePatch(interactable) as Object : null;
            Object retainedPokeSurface = IsUsablePointingPatch(currentPokeSurface) ? currentPokeSurface : null;
            Object surface = FindReplacementCanvasSurface(interactable, receiver, canvas, mesh,
                setPoke && retainedPokeSurface == null, setDistance && retainedDistanceSurface == null);
            if (setPoke)
            {
                Object pokeSurface = retainedPokeSurface != null ? retainedPokeSurface : surface;
                if (IsUsablePointingPatch(pokeSurface))
                {
                    SetSurface(interactable, pokeSurface, enable: true);
                }
                else
                {
                    RemoveLocalComponents(interactable, typeof(PokeSetup));
                }
            }
            if (setDistance)
            {
                Object distanceSurface = retainedDistanceSurface != null ? retainedDistanceSurface : surface;
                if (distanceSurface != null && distanceMethods.HasFlag(PointingMethods.Gaze) &&
                    (mesh != null || canvas.renderMode == RenderMode.WorldSpace))
                {
                    SetUpGazeTargeting(interactable, canvas, null, mesh, distanceSurface,
                        useExistingSurface: retainedDistanceSurface != null);
                }
                else if (distanceSurface != null)
                {
                    ConfigureDistancePointing(interactable, distanceSurface, null, resetBackingSurface: previous != null);
                }
                else
                {
                    RemoveLocalComponents(interactable, typeof(SurfaceConfig));
                }
            }
            RemoveUnusedSetup(interactable);
            return canvas.gameObject;
        }

        private static Object FindReplacementCanvasSurface(Interactable interactable, PointableElement receiver, Canvas canvas,
            CanvasMesh mesh, bool setPoke, bool setDistance)
        {
            if (!(setPoke || setDistance))
            {
                return null;
            }
            if (setPoke && !setDistance &&
                SharesCanvasSurface(receiver, GetUIDistanceTarget(interactable)) &&
                GetPointingSurface(interactable) is Object distanceSurface && IsUsablePointingPatch(distanceSurface))
            {
                return distanceSurface;
            }
            if (setDistance && !setPoke &&
                SharesCanvasSurface(receiver, GetElement(interactable, InteractionModality.Poke)) &&
                GetSurfacePatch(interactable) is Object pokeSurface && IsUsablePointingPatch(pokeSurface))
            {
                return pokeSurface;
            }
            if (mesh != null)
            {
                return FindUniquePointingSurface(mesh.GetComponentsInChildren<MonoBehaviour>());
            }
            if (canvas.renderMode != RenderMode.WorldSpace)
            {
                return null;
            }

            RectTransform panel = GetCanvasPanel(interactable, canvas, useCanvasBounds: true);
            return panel == null ? null : FindPointingSurface(interactable, panel) ??
                CreatePanelSurface(panel, "Pointing Surface", "Assign Target Canvas");
        }

        public static GameObject GeneratePointingCanvas(Interactable interactable, IReadOnlyList<InteractionModality> modalities)
        {
            const string undoName = "Generate Canvas";
            PointingMethods selected = GetPointingSelection(interactable, InteractionModality.CanvasRay);
            var canvasObject = new GameObject("Canvas", typeof(RectTransform)) { layer = interactable.gameObject.layer };
            if (canvasObject.scene != interactable.gameObject.scene)
            {
                SceneManager.MoveGameObjectToScene(canvasObject, interactable.gameObject.scene);
            }
            Undo.RegisterCreatedObjectUndo(canvasObject, undoName);

            var panel = (RectTransform)canvasObject.transform;
            var parentCanvas = interactable.GetComponentInParent<Canvas>(includeInactive: true);
            if (parentCanvas == null || parentCanvas.rootCanvas.renderMode == RenderMode.WorldSpace)
            {
                Undo.SetTransformParent(panel, interactable.transform, undoName);
                Undo.RecordObject(panel, undoName);
                panel.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            }
            else
            {
                Undo.RecordObject(panel, undoName);
                panel.SetPositionAndRotation(interactable.transform.position, interactable.transform.rotation);
            }
            panel.sizeDelta = new Vector2(320f, 180f);
            panel.localScale = Vector3.one * 0.001f;

            var canvas = Undo.AddComponent<Canvas>(canvasObject);
            Undo.RecordObject(canvas, undoName);
            canvas.renderMode = RenderMode.WorldSpace;
            Undo.AddComponent<GraphicRaycaster>(canvasObject);

            var collider = Undo.AddComponent<BoxCollider>(canvasObject);
            Undo.RecordObject(collider, undoName);
            collider.isTrigger = true;
            collider.center = panel.rect.center;
            collider.size = new Vector3(panel.rect.width, panel.rect.height, 2f);
            AddColliderLink(canvasObject, interactable);

            bool setUpPoke = modalities.Contains(InteractionModality.Poke) && selected.HasFlag(PointingMethods.Poke);
            bool setUpDistance = modalities.Contains(InteractionModality.CanvasRay) &&
                (selected & PointingMethods.RayAndGaze) != PointingMethods.None;
            ClippedPlaneSurface surface = null;
            if (setUpPoke || setUpDistance)
            {
                surface = CreatePanelSurface(panel, "Pointing Surface", undoName);
            }
            if (setUpPoke)
            {
                SetSurface(interactable, surface, enable: true);
            }
            foreach (InteractionModality modality in modalities)
            {
                SetPointingCanvas(interactable, modality, canvas);
            }
            if (setUpDistance)
            {
                if (selected.HasFlag(PointingMethods.Gaze))
                {
                    SetUpGazeTargeting(interactable, canvas, null, null, surface, useExistingSurface: false);
                }
                else
                {
                    ConfigureDistancePointing(interactable, surface, null, resetBackingSurface: true);
                }
            }
            return canvasObject;
        }

        public static MeshFilter[] FindGazeSpotlightMeshes(Interactable interactable)
        {
            var grabbable = GetElement(interactable, InteractionModality.Grab) as Grabbable;
            if (grabbable == null)
            {
                return Array.Empty<MeshFilter>();
            }
            Transform root = interactable.transform.IsChildOf(grabbable.transform)
                ? grabbable.transform : interactable.transform;
            if (root.GetComponentsInChildren<FilteredPointable>(true)
                .Concat(GetParentComponents<FilteredPointable>(root, includeInactive: true))
                .Any(filter => filter.TryGetComponent(out InteractableGazeHover3DVisual _) &&
                    GetReference<Object>(filter, "_pointable") == grabbable))
            {
                return Array.Empty<MeshFilter>();
            }
            IEnumerable<MeshFilter> meshes = root.GetComponentsInChildren<MeshFilter>().Where(mesh =>
            {
                Interactable owner = mesh.GetComponentInParent<Interactable>();
                return owner == null || owner == interactable;
            });
            return meshes.Concat(GetParentComponents<MeshFilter>(root))
                .Where(mesh => mesh.sharedMesh != null && mesh.sharedMesh.subMeshCount > 0 &&
                    mesh.TryGetComponent(out MeshRenderer renderer) && renderer.enabled)
                .ToArray();
        }

        public static Material GetGazeSpotlightMaterial() =>
            AssetDatabase.LoadAssetAtPath<Material>(SpotlightMaterialPath);

        public static bool IsGazeSpotlightDismissed(Interactable interactable) =>
            SessionState.GetBool(Key(interactable, "DismissGazeSpotlight"), false);

        public static void DismissGazeSpotlight(Interactable interactable) =>
            SessionState.SetBool(Key(interactable, "DismissGazeSpotlight"), true);

        public static GameObject AddGazeSpotlight(Interactable interactable, MeshFilter source, Material material)
        {
            var grabbable = GetElement(interactable, InteractionModality.Grab) as Grabbable;
            if (grabbable == null || source == null || source.sharedMesh == null || material == null || GazeGrab == null)
            {
                return null;
            }

            const string undoName = "Add Gaze Spotlight";
            var effect = new GameObject("Gaze Hover Effect") { layer = source.gameObject.layer };
            effect.transform.SetParent(source.transform, false);
            Undo.RegisterCreatedObjectUndo(effect, undoName);

            var mesh = Undo.AddComponent<MeshFilter>(effect);
            Undo.RecordObject(mesh, undoName);
            mesh.sharedMesh = source.sharedMesh;

            var renderer = Undo.AddComponent<MeshRenderer>(effect);
            Undo.RecordObject(renderer, undoName);
            renderer.sharedMaterials = Enumerable.Repeat(material, source.sharedMesh.subMeshCount).ToArray();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.enabled = false;

            var properties = Undo.AddComponent<MaterialPropertyBlockEditor>(effect);
            using var propertyEditor = new SerializedObject(properties);
            SerializedProperty renderers = propertyEditor.FindProperty("_renderers");
            renderers.arraySize = 1;
            renderers.GetArrayElementAtIndex(0).objectReferenceValue = renderer;
            propertyEditor.FindProperty("_updateEveryFrame").boolValue = false;
            propertyEditor.ApplyModifiedProperties();

            var pointable = Undo.AddComponent<FilteredPointable>(effect);
            Undo.RecordObject(pointable, undoName);
            pointable.InjectAllFilteredPointable(grabbable, new InteractionTagFilter(new InteractionTagList(GazeGrab)));

            var visual = Undo.AddComponent<InteractableGazeHover3DVisual>(effect);
            Undo.RecordObject(visual, undoName);
            visual.InjectAllInteractableGazeHover3DVisual(new List<IPointable> { pointable }, renderer, properties);
            return effect;
        }

        private static Canvas GetFlatCanvas(Interactable interactable, Object element)
        {
            if (element is PointableCanvas pointable && pointable.Canvas != null)
            {
                return pointable.Canvas;
            }
            var (meshes, canvases) = GetPointingTargets(interactable);
            return meshes.Length == 0 ? SelectCanvas(interactable, canvases) : null;
        }

        private static Canvas SelectCanvas(Interactable interactable, Canvas[] canvases) =>
            interactable.TryGetComponent(out Canvas canvas) ? canvas : canvases.Length == 1 ? canvases[0] : null;

        public static RectTransform GetFlatPokePanel(Interactable interactable) =>
            GetFlatPanel(interactable, InteractionModality.Poke, out _);

        private static RectTransform GetFlatPanel(Interactable interactable, InteractionModality modality, out Canvas canvas)
        {
            canvas = null;
            PointableElement element = GetCanvasReceiver(GetElement(interactable, modality));
            if (element is PointableCanvasMesh)
            {
                return null;
            }

            canvas = GetFlatCanvas(interactable, element);
            if (canvas == null || !canvas.isActiveAndEnabled || canvas.renderMode != RenderMode.WorldSpace)
            {
                return null;
            }

            bool canUseCanvasBounds = canvas.transform.IsChildOf(interactable.transform) ||
                (modality == InteractionModality.Poke && element is PointableCanvas);
            return GetCanvasPanel(interactable, canvas, canUseCanvasBounds);
        }

        private static RectTransform GetCanvasPanel(Interactable interactable, Canvas canvas, bool useCanvasBounds)
        {
            RectTransform panel = interactable.transform is RectTransform rect && rect.IsChildOf(canvas.transform)
                ? rect : useCanvasBounds ? canvas.transform as RectTransform : null;
            return panel != null && panel.rect.width > 0f && panel.rect.height > 0f ? panel : null;
        }

        public static GameObject GeneratePokeSurface(Interactable interactable)
        {
            if (HasUsablePokeSurface(interactable) || AssignExistingPokeSurface(interactable))
            {
                return null;
            }

            RectTransform panel = GetFlatPokePanel(interactable);
            if (panel == null)
            {
                return null;
            }

            const string undoName = "Generate Poke Surface";
            ClippedPlaneSurface surface = CreatePanelSurface(panel, "Poke Surface", undoName);
            SetSurface(interactable, surface, enable: true);
            return surface.gameObject;
        }

        public static Component GetUIDistanceTarget(Interactable interactable)
        {
            Component[] receivers = GetConnectedPointingElements(interactable)
                .Where(connection => (connection.Methods & PointingMethods.RayAndGaze) != PointingMethods.None &&
                    IsCanvasPointable(connection.Element))
                .Select(connection => connection.Element).Distinct().ToArray();
            Component first = receivers.FirstOrDefault();
            return first != null && receivers.All(receiver => SharesCanvasSurface(first, receiver)) ? first : null;
        }

        private static bool SharesCanvasSurface(Object first, Object second)
        {
            Canvas canvas = GetPointingTargetCanvas(first);
            if (canvas == null || canvas != GetPointingTargetCanvas(second))
            {
                return false;
            }

            PointableElement firstReceiver = GetCanvasReceiver(first);
            PointableElement secondReceiver = GetCanvasReceiver(second);
            return firstReceiver is PointableCanvasMesh
                ? secondReceiver is PointableCanvasMesh && GetGazeCanvasMesh(firstReceiver) is CanvasMesh mesh &&
                    mesh == GetGazeCanvasMesh(secondReceiver)
                : secondReceiver is PointableCanvas;
        }

        public static bool HasAssignedPointingSurface(Interactable interactable) =>
            interactable.TryGetComponent(out SurfaceConfig config) && HasSurfaceConfigTarget(config, requireActive: false);

        private static bool CompleteUIPointingSurfaces(Interactable interactable)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorUtility.IsPersistent(interactable))
            {
                return false;
            }

            bool hasPoke = HasSetup(interactable, InteractionModality.Poke);
            bool changed = hasPoke && CompletePokeSurface(interactable);
            if (HasAssignedPointingSurface(interactable) || WasSurfaceCleared(interactable, poke: false))
            {
                return changed;
            }

            Component target = GetUIDistanceTarget(interactable);
            Canvas canvas = target != null ? GetGazeTargetCanvas(target) : null;
            if (canvas == null || canvas.gameObject.scene != interactable.gameObject.scene)
            {
                return changed;
            }

            Object surface = hasPoke && GetSurfacePatch(interactable) is ISurfacePatch patch && IsUsablePokePatch(patch) &&
                SharesCanvasSurface(target, GetElement(interactable, InteractionModality.Poke)) ? patch as Object : null;
            if (surface == null && target is PointableCanvasMesh)
            {
                CanvasMesh mesh = GetGazeCanvasMesh(target);
                if (mesh != null)
                {
                    surface = FindGazeMeshSurface(interactable, canvas, mesh);
                }
            }
            else if (surface == null && GetCanvasPanel(interactable, canvas, useCanvasBounds: true) is RectTransform panel &&
                panel != null)
            {
                surface = FindPointingSurface(interactable, panel) ??
                    CreatePanelSurface(panel, "Pointing Surface", "Set Up UI Pointing Surface");
            }
            if (surface == null)
            {
                return changed;
            }

            SetUIPointingSurface(interactable, surface);
            return true;
        }

        private static void SetUIPointingSurface(Interactable interactable, Object surface)
        {
            var gazeCanvas = interactable.TryGetComponent(out SurfaceConfig config)
                ? GetReference<ConecastableCanvas>(config, "_canvas") : null;
            ConfigureDistancePointing(interactable, surface, gazeCanvas, resetBackingSurface: false);
            if (HasSetup(interactable, InteractionModality.Poke))
            {
                CompletePokeSurface(interactable);
            }
        }

        public static Canvas GetGazeTargetCanvas(Component element)
        {
            Canvas canvas = GetPointingTargetCanvas(element);
            return canvas != null && canvas.isActiveAndEnabled &&
                (element is PointableCanvasMesh || canvas.renderMode == RenderMode.WorldSpace) ? canvas : null;
        }

        public static bool HasUsableGazeCanvas(Interactable interactable, Component element)
        {
            Canvas canvas = GetGazeTargetCanvas(element);
            if (canvas == null || !interactable.TryGetComponent(out SurfaceConfig config) ||
                !config.isActiveAndEnabled || !HasSurfaceConfigTarget(config))
            {
                return false;
            }

            var root = GetReference<ConecastableCanvas>(config, "_canvas");
            if (root == null || !root.isActiveAndEnabled || !canvas.transform.IsChildOf(root.transform))
            {
                return false;
            }

            CanvasMesh mesh = GetGazeCanvasMesh(element);
            if (element is PointableCanvasMesh && mesh == null)
            {
                return false;
            }

            return GetGazeCanvases(canvas).All(target =>
                target.TryGetComponent(out ConecastableCanvas gazeCanvas) && gazeCanvas.enabled &&
                (mesh == null || GetGazeMeshSurface(gazeCanvas, mesh) != null));
        }

        public static CanvasMesh GetGazeCanvasMesh(Component element)
        {
            var mesh = element is PointableCanvasMesh ? GetReference<CanvasMesh>(element, "_canvasMesh") : null;
            return IsGazeCanvasMeshFor(element, mesh) ? mesh : null;
        }

        public static bool IsGazeCanvasMeshFor(Component element, CanvasMesh mesh) =>
            mesh != null && GetMeshCanvas(mesh) is Canvas canvas && canvas != null &&
            canvas == GetPointingTargetCanvas(element);

        public static void AssignGazeCanvasMesh(Component element, CanvasMesh mesh) =>
            SetReference(element, "_canvasMesh", mesh);

        public static Object FindGazeMeshSurface(Interactable interactable, Canvas canvas, CanvasMesh mesh)
        {
            Object surface = canvas.TryGetComponent(out ConecastableCanvas gazeCanvas)
                ? GetGazeMeshSurface(gazeCanvas, mesh) : null;
            if (surface != null)
            {
                return surface;
            }

            surface = GetPointingSurface(interactable);
            if (IsUsableGazeSurface(surface))
            {
                return surface;
            }

            return FindUniquePointingSurface(mesh.GetComponentsInChildren<MonoBehaviour>());
        }

        public static bool NeedsGazeSurfaceAssignment(Interactable interactable, Canvas canvas) =>
            (!interactable.TryGetComponent(out SurfaceConfig config) || !HasSurfaceConfigTarget(config)) &&
            GetCanvasPanel(interactable, canvas, useCanvasBounds: true) == null;

        public static Object ResolvePointingSurface(Object dropped) =>
            dropped is GameObject go ? FindUniquePointingSurface(go.GetComponents<MonoBehaviour>()) :
                IsUsableGazeSurface(dropped) ? dropped : null;

        public static bool IsUsablePointingPatch(Object surface) =>
            surface != null && surface is ISurfacePatch patch && IsUsablePokePatch(patch);

        public static GameObject ReplacePointingSurface(Interactable interactable, Object surface, PointingMethods methods)
        {
            if (methods.HasFlag(PointingMethods.Poke))
            {
                SetSurface(interactable, surface, enable: true);
            }
            if ((methods & PointingMethods.RayAndGaze) != PointingMethods.None)
            {
                var gazeCanvas = interactable.TryGetComponent(out SurfaceConfig config)
                    ? GetReference<ConecastableCanvas>(config, "_canvas") : null;
                if (methods.HasFlag(PointingMethods.Gaze))
                {
                    Component target = GetUIDistanceTarget(interactable);
                    Canvas canvas = target != null ? GetGazeTargetCanvas(target) : null;
                    CanvasMesh mesh = target != null ? GetGazeCanvasMesh(target) : null;
                    Canvas root = gazeCanvas != null ? gazeCanvas.GetComponent<Canvas>() : null;
                    bool hasMatchingRoot = canvas != null && root != null && canvas.transform.IsChildOf(root.transform);
                    if (canvas != null && (target is not PointableCanvasMesh || mesh != null) &&
                        (!hasMatchingRoot || mesh != null))
                    {
                        gazeCanvas = WireGazeCanvases(interactable, hasMatchingRoot ? root : canvas, mesh, surface,
                            new[] { canvas }).Root;
                    }
                }
                ConfigureDistancePointing(interactable, surface, gazeCanvas, resetBackingSurface: false);
            }
            return (surface as Component)?.gameObject;
        }

        /// <summary>
        /// Clears the surface for <paramref name="methods"/> and stops it from being filled in again
        /// automatically until a surface is assigned.
        /// </summary>
        public static void ClearPointingSurface(Interactable interactable, PointingMethods methods)
        {
            if (methods.HasFlag(PointingMethods.Poke))
            {
                SetSurfaceCleared(interactable, poke: true, cleared: true);
                DismissAutoPick(interactable, InteractionModality.Poke, surface: true);
                if (interactable.TryGetComponent(out PokeSetup pokeSetup))
                {
                    SetReference(pokeSetup, "_surfacePatch", null);
                }
            }
            if ((methods & PointingMethods.RayAndGaze) != PointingMethods.None)
            {
                SetSurfaceCleared(interactable, poke: false, cleared: true);
                if (interactable.TryGetComponent(out SurfaceConfig config))
                {
                    SetReference(config, "_surface", null);
                }
            }
            RemoveUnusedSetup(interactable);
        }

        private static bool IsUsableGazeSurface(Object surface) =>
            surface != null && surface is ISurface && IsActiveIfBehaviour(surface);

        public static GameObject SetUpGazeTargeting(Interactable interactable, Canvas canvas, IEnumerable<Canvas> targets,
            CanvasMesh mesh, Object surface, bool useExistingSurface = true)
        {
            const string undoName = "Set Up Gaze Targeting";
            if (mesh != null && !IsUsableGazeSurface(surface))
            {
                return null;
            }

            bool needsSurface = !interactable.TryGetComponent(out SurfaceConfig config) || !useExistingSurface ||
                !HasSurfaceConfigTarget(config);
            if (needsSurface && surface == null)
            {
                RectTransform panel = GetCanvasPanel(interactable, canvas, useCanvasBounds: true);
                if (panel == null)
                {
                    return null;
                }
                surface = FindPointingSurface(interactable, panel) ??
                    CreatePanelSurface(panel, "Distance Pointing Surface", undoName);
            }

            var gaze = WireGazeCanvases(interactable, canvas, mesh, surface, targets);
            ConfigureDistancePointing(interactable, needsSurface ? surface : null, gaze.Root,
                resetBackingSurface: !useExistingSurface);
            if (HasSetup(interactable, InteractionModality.Poke))
            {
                CompletePokeSurface(interactable);
            }
            return gaze.ChangedCanvas != null ? gaze.ChangedCanvas : canvas.gameObject;
        }

        private static void ConfigureDistancePointing(Interactable interactable, Object surface, ConecastableCanvas gazeCanvas,
            bool resetBackingSurface)
        {
            if (!interactable.TryGetComponent(out SurfaceConfig config))
            {
                config = Undo.AddComponent<SurfaceConfig>(interactable.gameObject);
            }

            using var serialized = new SerializedObject(config);
            serialized.FindProperty("m_Enabled").boolValue = true;
            serialized.FindProperty("_canvas").objectReferenceValue = gazeCanvas;
            if (surface != null)
            {
                serialized.FindProperty("_surfaceType").enumValueIndex = (int)SurfaceConfig.SurfaceType.Surface;
                serialized.FindProperty("_surface").objectReferenceValue = surface;
                SetSurfaceCleared(interactable, poke: false, cleared: false);
            }
            if (resetBackingSurface)
            {
                serialized.FindProperty("_backingSurface").objectReferenceValue = null;
            }
            serialized.ApplyModifiedProperties();
        }

        private static bool HasSurfaceConfigTarget(SurfaceConfig config, bool requireActive = true)
        {
            using var serialized = new SerializedObject(config);
            if (config.Type == SurfaceConfig.SurfaceType.Surface)
            {
                Object surface = serialized.FindProperty("_surface").objectReferenceValue;
                return requireActive ? IsUsableGazeSurface(surface) : surface != null;
            }

            SerializedProperty colliders = serialized.FindProperty("_colliders");
            for (int i = 0; i < colliders.arraySize; i++)
            {
                var collider = colliders.GetArrayElementAtIndex(i).objectReferenceValue as Collider;
                if (collider != null && (!requireActive || (collider.enabled && collider.gameObject.activeInHierarchy)))
                {
                    return true;
                }
            }
            return false;
        }

        private static IEnumerable<Canvas> GetGazeCanvases(Canvas root)
        {
            yield return root;
            var canvases = new HashSet<Canvas> { root };
            foreach (Graphic graphic in root.GetComponentsInChildren<Graphic>(true))
            {
                if (graphic.raycastTarget && graphic.GetComponentInParent<Selectable>(true) != null &&
                    graphic.GetComponentInParent<Canvas>(true) is Canvas canvas && canvases.Add(canvas))
                {
                    yield return canvas;
                }
            }
        }

        private static Object GetGazeMeshSurface(ConecastableCanvas canvas, CanvasMesh mesh)
        {
            while (canvas.InheritMeshFromParent &&
                canvas.transform.parent?.GetComponentInParent<ConecastableCanvas>(true) is ConecastableCanvas parent)
            {
                canvas = parent;
            }

            using var serialized = new SerializedObject(canvas);
            Object surface = serialized.FindProperty("_surface").objectReferenceValue;
            return serialized.FindProperty("_canvasMesh").objectReferenceValue == mesh &&
                IsUsableGazeSurface(surface) ? surface : null;
        }

        private static (ConecastableCanvas Root, GameObject ChangedCanvas) WireGazeCanvases(
            Interactable interactable, Canvas root, CanvasMesh mesh, Object surface, IEnumerable<Canvas> targets = null)
        {
            IEnumerable<Canvas> canvases = GetGazeCanvases(root);
            if (targets != null)
            {
                canvases = canvases.Concat(targets).Distinct();
            }
            GameObject changedCanvas = null;
            foreach (Canvas canvas in canvases)
            {
                bool added = !canvas.TryGetComponent(out ConecastableCanvas gazeCanvas);
                if (added)
                {
                    gazeCanvas = Undo.AddComponent<ConecastableCanvas>(canvas.gameObject);
                }

                using var serialized = new SerializedObject(gazeCanvas);
                serialized.FindProperty("m_Enabled").boolValue = true;
                if (mesh != null && GetGazeMeshSurface(gazeCanvas, mesh) == null)
                {
                    serialized.FindProperty("_inheritMeshFromParent").boolValue = canvas != root;
                    if (canvas == root)
                    {
                        serialized.FindProperty("_canvasMesh").objectReferenceValue = mesh;
                        serialized.FindProperty("_surface").objectReferenceValue = surface;
                    }
                }
                bool modified = serialized.ApplyModifiedProperties();
                if (changedCanvas == null && (added || modified) &&
                    InteractableEditor.IsSetupPingTarget(interactable, canvas.gameObject))
                {
                    changedCanvas = canvas.gameObject;
                }
            }
            return (root.GetComponent<ConecastableCanvas>(), changedCanvas);
        }

        private static Object FindPointingSurface(Interactable interactable, RectTransform panel)
        {
            ClippedPlaneSurface[] fitted = FindFittedPanelSurfaces(panel).ToArray();
            return GetSurfacePatch(interactable) is ClippedPlaneSurface pokePatch && fitted.Contains(pokePatch)
                ? pokePatch : fitted.FirstOrDefault();
        }

        private static IEnumerable<ClippedPlaneSurface> FindFittedPanelSurfaces(RectTransform panel) =>
            panel == null ? Enumerable.Empty<ClippedPlaneSurface>() : panel.Cast<Transform>()
                .SelectMany(child => child.GetComponents<ClippedPlaneSurface>())
                .Where(surface => IsUsablePokePatch(surface) &&
                    surface.TryGetComponent(out RectTransformBoundsClipperDriver _));

        private static Object FindUniquePointingSurface(IEnumerable<MonoBehaviour> components)
        {
            MonoBehaviour[] surfaces = components.Where(IsUsableGazeSurface).ToArray();
            var backingSurfaces = new HashSet<ISurface>(surfaces.OfType<ISurfacePatch>().Select(patch => patch.BackingSurface));
            MonoBehaviour[] candidates = surfaces.Where(component =>
                !backingSurfaces.Contains((ISurface)component)).ToArray();
            return candidates.Length == 1 ? candidates[0] : null;
        }

        private static ClippedPlaneSurface CreatePanelSurface(RectTransform panel, string name, string undoName)
        {
            var surfaceObject = new GameObject(name, typeof(RectTransform), typeof(LayoutElement));
            Undo.RegisterCreatedObjectUndo(surfaceObject, undoName);
            var layout = surfaceObject.GetComponent<LayoutElement>();
            Undo.RecordObject(layout, undoName);
            layout.ignoreLayout = true;

            var rect = (RectTransform)surfaceObject.transform;
            Undo.SetTransformParent(rect, panel, undoName);
            Undo.RecordObject(rect, undoName);
            rect.localRotation = Quaternion.identity;
            rect.localScale = Vector3.one;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition3D = Vector3.zero;
            rect.sizeDelta = Vector2.zero;

            var plane = Undo.AddComponent<PlaneSurface>(surfaceObject);
            var clipper = Undo.AddComponent<BoundsClipper>(surfaceObject);
            Undo.RecordObject(clipper, undoName);
            clipper.Size = new Vector3(panel.rect.width, panel.rect.height, 0.01f);
            var driver = Undo.AddComponent<RectTransformBoundsClipperDriver>(surfaceObject);
            SetReference(driver, "_boundsClipper", clipper);

            var patch = Undo.AddComponent<ClippedPlaneSurface>(surfaceObject);
            using var serialized = new SerializedObject(patch);
            serialized.FindProperty("_planeSurface").objectReferenceValue = plane;
            SerializedProperty clippers = serialized.FindProperty("_clippers");
            clippers.arraySize = 1;
            clippers.GetArrayElementAtIndex(0).objectReferenceValue = clipper;
            serialized.ApplyModifiedProperties();

            return patch;
        }

        #endregion

        #region Session state

        private static string Key(Interactable interactable, string name) =>
            $"{KeyPrefix}{interactable.GetInstanceID()}.{name}";

        /// <summary>
        /// Whether the editor picked the modality's element (or Poke's surface, with
        /// <paramref name="surface"/>) out of several candidates, and the user has not dismissed it.
        /// </summary>
        public static bool WasAutoPicked(Interactable interactable, InteractionModality modality, bool surface = false) =>
            SessionState.GetBool(Key(interactable, $"AutoPicked.{modality}{(surface ? ".Surface" : "")}"), false);

        public static void DismissAutoPick(Interactable interactable, InteractionModality modality, bool surface = false) =>
            SessionState.EraseBool(Key(interactable, $"AutoPicked.{modality}{(surface ? ".Surface" : "")}"));

        private static void SetAutoPicked(Interactable interactable, InteractionModality modality, bool surface, int candidateCount)
        {
            if (candidateCount > 1)
            {
                SessionState.SetBool(Key(interactable, $"AutoPicked.{modality}{(surface ? ".Surface" : "")}"), true);
            }
        }

        private static string ClearedSurfaceKey(Interactable interactable, bool poke) =>
            Key(interactable, poke ? "SurfaceCleared.Poke" : "SurfaceCleared.Distance");

        /// <summary>
        /// Whether the user cleared the Poke surface (or, without <paramref name="poke"/>, the distance
        /// pointing surface), so it is not filled in again automatically.
        /// </summary>
        private static bool WasSurfaceCleared(Interactable interactable, bool poke) =>
            SessionState.GetBool(ClearedSurfaceKey(interactable, poke), false);

        private static void SetSurfaceCleared(Interactable interactable, bool poke, bool cleared)
        {
            if (cleared)
            {
                SessionState.SetBool(ClearedSurfaceKey(interactable, poke), true);
            }
            else
            {
                SessionState.EraseBool(ClearedSurfaceKey(interactable, poke));
            }
        }

        #endregion

        #region Turning on

        public static void SelectCategory(Interactable interactable, InteractionModality category)
        {
            int undoGroup = BeginUndo("Choose Interaction Type");
            try
            {
                PointableElementConnection connection = GetConnection(interactable);
                List<Entry> entries = ReadEntries(connection);
                bool hasChosenSetup = entries.Any(entry => HasCategory(entry, category));
                RemoveIncompatibleSurfaceConfig(interactable, entries, category, hasChosenSetup);
                KeepCategoryEntries(connection, entries, category);

                if (hasChosenSetup)
                {
                    CompletePending(interactable, category == InteractionModality.Grab ? null : category);
                }
                else if (category == InteractionModality.Grab)
                {
                    Complete(interactable, category, null, startSetup: true);
                }
                else
                {
                    SetPointingSelection(interactable, category,
                        category == InteractionModality.CanvasRay ? PointingMethods.All : PointingMethods.RayAndGaze);
                }
                RemoveUnusedSetup(interactable);
            }
            catch
            {
                Undo.RevertAllDownToGroup(undoGroup);
                throw;
            }
            EndUndo(undoGroup);
        }

        private static void KeepCategoryEntries(PointableElementConnection connection, List<Entry> entries,
            InteractionModality category)
        {
            if (connection == null)
            {
                return;
            }

            using var serialized = new SerializedObject(connection);
            SerializedProperty list = serialized.FindProperty("_pointableElements");
            for (int i = entries.Count - 1; i >= 0; i--)
            {
                Entry entry = entries[i];
                if (entry.Mode != InteractionFilterMode.Tags)
                {
                    continue;
                }

                List<InteractionTag> kept = entry.Required.Where(tag => KeepCategoryTag(entry, category, tag)).ToList();
                if (kept.Count == entry.Required.Count)
                {
                    continue;
                }
                if (kept.Count == 0)
                {
                    list.DeleteArrayElementAtIndex(i);
                }
                else
                {
                    WriteTags(list.GetArrayElementAtIndex(i).FindPropertyRelative(RequiredPath), kept);
                }
            }
            serialized.ApplyModifiedProperties();
        }

        private static bool KeepCategoryTag(Entry entry, InteractionModality category, InteractionTag tag)
        {
            if (IsGrabTag(tag))
            {
                return category == InteractionModality.Grab && IsTaggedFor(entry, InteractionModality.Grab);
            }
            if (tag == Poke)
            {
                return category == InteractionModality.CanvasRay && IsTaggedFor(entry, InteractionModality.Poke);
            }
            return !IsDistancePointingTag(tag) ||
                (category != InteractionModality.Grab && IsTaggedFor(entry, category));
        }

        private static void RemoveIncompatibleSurfaceConfig(Interactable interactable, List<Entry> entries,
            InteractionModality category, bool hasChosenSetup)
        {
            if (category == InteractionModality.Grab || UsesCustomConnections(interactable, entries) ||
                !CanCleanUp(interactable) || !interactable.TryGetComponent(out SurfaceConfig config) ||
                config.GetType() != typeof(SurfaceConfig))
            {
                return;
            }

            if (category == InteractionModality.CanvasRay)
            {
                if (!hasChosenSetup && entries.Any(entry => HasCategory(entry, InteractionModality.Ray)))
                {
                    Undo.DestroyObjectImmediate(config);
                }
                return;
            }

            if (entries.Any(entry => HasCategory(entry, InteractionModality.CanvasRay)) &&
                (!hasChosenSetup || UsesCanvasSurface(interactable, config)))
            {
                Undo.DestroyObjectImmediate(config);
            }
        }

        private static bool UsesCanvasSurface(Interactable interactable, SurfaceConfig config)
        {
            if (GetReference<ConecastableCanvas>(config, "_canvas") != null)
            {
                return true;
            }

            if (GetPointingSurface(interactable) is not Component surface || surface == null)
            {
                return false;
            }
            if (surface == GetSurfacePatch(interactable) as Object)
            {
                return true;
            }

            return GetConnectedPointingElements(interactable).Any(connection =>
                (GetPointingTargetCanvas(connection.Element) is Canvas canvas && canvas != null &&
                    surface.transform.IsChildOf(canvas.transform) &&
                    (canvas.gameObject != interactable.gameObject ||
                        surface.TryGetComponent(out RectTransformBoundsClipperDriver _))) ||
                (GetGazeCanvasMesh(connection.Element) is CanvasMesh mesh && mesh != null &&
                    surface.transform.IsChildOf(mesh.transform)));
        }

        public static bool CompletePending(Interactable interactable, InteractionModality? pointingCategory)
        {
            bool changed = false;
            foreach (InteractionModality modality in Enum.GetValues(typeof(InteractionModality)))
            {
                if (modality != InteractionModality.Grab && modality != pointingCategory &&
                    !(modality == InteractionModality.Poke && pointingCategory == InteractionModality.CanvasRay))
                {
                    continue;
                }
                if (HasSetup(interactable, modality) && NeedsReceiver(interactable, modality))
                {
                    changed |= Complete(interactable, modality, null);
                }
            }
            if (pointingCategory == InteractionModality.CanvasRay)
            {
                changed |= CompleteUIPointingSurfaces(interactable);
            }
            else if (pointingCategory == InteractionModality.Ray)
            {
                changed |= Complete3DPointingEvents(interactable);
            }
            return changed;
        }

        public static PointingMethods GetPointingSelection(Interactable interactable, InteractionModality category)
        {
            PointingMethods methods = PointingMethods.None;
            foreach (Entry entry in ReadEntries(GetConnection(interactable)))
            {
                if (category == InteractionModality.CanvasRay && IsTaggedFor(entry, InteractionModality.Poke))
                {
                    methods |= PointingMethods.Poke;
                }
                if (IsTaggedFor(entry, category))
                {
                    methods |= GetPointingMethods(entry);
                }
            }
            return methods;
        }

        public static void SetPointingSelection(Interactable interactable, InteractionModality category, PointingMethods selected)
        {
            int undoGroup = BeginUndo("Change Pointing Methods");
            if (category == InteractionModality.CanvasRay)
            {
                bool wantsPoke = selected.HasFlag(PointingMethods.Poke);
                bool hasPoke = HasSetup(interactable, InteractionModality.Poke);
                if (wantsPoke && !hasPoke)
                {
                    Complete(interactable, InteractionModality.Poke, null, startSetup: true);
                }
                else if (!wantsPoke && hasPoke)
                {
                    RemoveInteractions(interactable, InteractionModality.Poke, cleanUp: false);
                }
            }

            PointingMethods distance = selected & PointingMethods.RayAndGaze;
            bool hasDistance = HasSetup(interactable, category);
            if (distance == PointingMethods.None)
            {
                if (hasDistance)
                {
                    RemoveInteractions(interactable, category, cleanUp: false);
                }
            }
            else if (!hasDistance)
            {
                Complete(interactable, category, null, distance, startSetup: true);
            }
            else if (distance != (GetPointingSelection(interactable, category) & PointingMethods.RayAndGaze))
            {
                SetPointingMethods(interactable, category, distance);
            }
            if (category == InteractionModality.CanvasRay)
            {
                CompleteUIPointingSurfaces(interactable);
            }
            RemoveUnusedSetup(interactable);
            EndUndo(undoGroup);
        }

        private static bool Complete(Interactable interactable, InteractionModality modality, Object element,
            PointingMethods distanceMethods = PointingMethods.RayAndGaze, bool startSetup = false)
        {
            if (!NeedsReceiver(interactable, modality))
            {
                return modality == InteractionModality.Poke && CompletePokeSurface(interactable);
            }

            if (element == null && (modality == InteractionModality.CanvasRay || modality == InteractionModality.Poke))
            {
                InteractionModality other = modality == InteractionModality.Poke
                    ? InteractionModality.CanvasRay : InteractionModality.Poke;
                Object otherReceiver = GetElement(interactable, other);
                if (otherReceiver != null && AcceptsReceiver(modality, otherReceiver))
                {
                    element = otherReceiver;
                }
            }
            if (element == null)
            {
                element = ReadEntries(GetConnection(interactable))
                    .Where(entry => entry.Mode == InteractionFilterMode.Tags && entry.Required.Count == 0 &&
                        (modality == InteractionModality.Grab ? IsGrabEntry(entry) : IsPointingEntry(entry)))
                    .Select(Receiver)
                    .FirstOrDefault(receiver => AcceptsReceiver(modality, receiver) &&
                        IsReceiverReady(receiver, requireGraphicRaycaster: false));
            }
            if (element == null)
            {
                List<Object> candidates = FindElementCandidates(interactable, modality);
                element = candidates.FirstOrDefault();
                SetAutoPicked(interactable, modality, false, candidates.Count);
            }
            if (element == null)
            {
                element = modality == InteractionModality.Grab
                    ? Undo.AddComponent<Grabbable>(interactable.gameObject)
                    : CreatePointingElement(interactable, modality);
            }
            if (element != null)
            {
                CompleteCanvasMeshWiring(interactable, element);
                ConnectReceiver(interactable, modality, element, distanceMethods);
                if (modality == InteractionModality.Poke)
                {
                    CompletePokeSurface(interactable);
                }
                else if (modality == InteractionModality.Ray && Is3DPointingReceiver(element))
                {
                    Complete3DPointingEvents(interactable);
                }
                return true;
            }
            if (!startSetup)
            {
                return false;
            }

            List<Entry> entries = ReadEntries(GetConnection(interactable));
            Object pendingReceiver = entries.FirstOrDefault(entry =>
                IsPendingReceiver(entry) && AcceptsReceiver(modality, entry.Element)).Element;
            if (pendingReceiver == null)
            {
                var pointable = Undo.AddComponent<PointableCanvas>(interactable.gameObject);
                pointable.enabled = false;
                pendingReceiver = pointable;
            }
            ConnectReceiver(interactable, modality, pendingReceiver, distanceMethods, pending: true);
            return true;
        }

        private static bool CompletePokeSurface(Interactable interactable) =>
            GetSurfacePatch(interactable) == null && !WasSurfaceCleared(interactable, poke: true) &&
            IsReceiverReady(GetElement(interactable, InteractionModality.Poke), requireGraphicRaycaster: false) &&
            AssignExistingPokeSurface(interactable);

        private static bool AssignExistingPokeSurface(Interactable interactable)
        {
            if (GetPointingSurface(interactable) is ISurfacePatch patch && IsUsablePokePatch(patch) &&
                SharesCanvasSurface(GetUIDistanceTarget(interactable), GetElement(interactable, InteractionModality.Poke)))
            {
                SetSurface(interactable, patch as Object);
                return true;
            }

            List<Object> candidates = FindSurfaceCandidates(interactable);
            Object surface = candidates.FirstOrDefault();
            SetAutoPicked(interactable, InteractionModality.Poke, true, candidates.Count);
            if (surface == null)
            {
                return false;
            }

            SetSurface(interactable, surface);
            return true;
        }

        /// <summary>
        /// Assigns the pressable patch, adding PokeSetup when needed.
        /// </summary>
        public static void SetSurface(Interactable interactable, Object surface, bool enable = false)
        {
            if (!interactable.TryGetComponent(out PokeSetup pokeSetup))
            {
                pokeSetup = Undo.AddComponent<PokeSetup>(interactable.gameObject);
            }
            using var serialized = new SerializedObject(pokeSetup);
            serialized.FindProperty("_surfacePatch").objectReferenceValue = surface;
            if (surface != null)
            {
                SetSurfaceCleared(interactable, poke: true, cleared: false);
            }
            if (enable)
            {
                serialized.FindProperty("m_Enabled").boolValue = true;
            }
            serialized.ApplyModifiedProperties();
        }

        public static Object GetPointingSurface(Interactable interactable) =>
            interactable.TryGetComponent(out SurfaceConfig config) &&
            config.Type == SurfaceConfig.SurfaceType.Surface
                ? GetReference<Object>(config, "_surface") : null;

        private static T GetReference<T>(Object target, string path) where T : Object
        {
            using var serialized = new SerializedObject(target);
            return serialized.FindProperty(path).objectReferenceValue as T;
        }

        private static void SetReference(Object target, string path, Object value)
        {
            using var so = new SerializedObject(target);
            so.FindProperty(path).objectReferenceValue = value;
            so.ApplyModifiedProperties();
        }

        /// <summary>
        /// Adds the modality to <paramref name="element"/>'s entry, creating the entry, and the
        /// connection, if needed. Ray and Poke share an entry when they share an element.
        /// </summary>
        private static void AddToEntry(Interactable interactable, InteractionModality modality, Object element,
            PointingMethods distanceMethods, bool pending)
        {
            PointableElementConnection connection = GetConnection(interactable);
            if (connection == null)
            {
                connection = Undo.AddComponent<PointableElementConnection>(interactable.gameObject);
                SetReference(connection, "_interactable", interactable);
            }

            var so = new SerializedObject(connection);
            SerializedProperty list = so.FindProperty("_pointableElements");
            SerializedProperty entry = null;
            SerializedProperty emptyEntry = null;
            for (int i = 0; i < list.arraySize; i++)
            {
                SerializedProperty candidate = list.GetArrayElementAtIndex(i);
                Object candidateReceiver = candidate.FindPropertyRelative(ElementPath).objectReferenceValue;
                bool hasTagFilter = candidate.FindPropertyRelative(ModePath).enumValueIndex == (int)InteractionFilterMode.Tags;
                bool hasExclusions = candidate.FindPropertyRelative(ExcludedPath).arraySize != 0;
                bool canShare = hasTagFilter && (!hasExclusions || pending) &&
                    candidate.FindPropertyRelative(RequiredMatchPath).enumValueIndex == (int)InteractionTagMatch.Any;
                if (candidateReceiver == element &&
                    (modality == InteractionModality.Grab || canShare))
                {
                    entry = candidate;
                    break;
                }
                if (emptyEntry == null && candidateReceiver == null && hasTagFilter && !hasExclusions &&
                    candidate.FindPropertyRelative(RequiredPath).arraySize == 0)
                {
                    emptyEntry = candidate;
                }
            }

            entry ??= emptyEntry ?? AddEntry(list, element);
            entry.FindPropertyRelative(ElementPath).objectReferenceValue = element;

            if (modality == InteractionModality.Grab)
            {
                WriteGrabMethods(entry, GrabMethods.All);
            }
            else if (modality != InteractionModality.Poke)
            {
                WritePointingMethods(entry, distanceMethods);
            }
            else
            {
                List<InteractionTag> required = ReadTags(entry.FindPropertyRelative(RequiredPath));
                if (!required.Contains(Poke))
                {
                    required.Add(Poke);
                    WriteTags(entry.FindPropertyRelative(RequiredPath), required);
                }
            }
            if (pending)
            {
                BlockPendingReceiver(entry);
            }
            so.ApplyModifiedProperties();
        }

        private static void BlockPendingReceiver(SerializedProperty entry)
        {
            entry.FindPropertyRelative(ExcludedMatchPath).enumValueIndex = (int)InteractionTagMatch.Any;
            WriteTags(entry.FindPropertyRelative(ExcludedPath), new List<InteractionTag> { Poke, RayPointing, GazePointing });
        }

        private static SerializedProperty AddEntry(SerializedProperty list, Object element)
        {
            list.arraySize++;
            SerializedProperty entry = list.GetArrayElementAtIndex(list.arraySize - 1);
            entry.FindPropertyRelative(ElementPath).objectReferenceValue = element;
            entry.FindPropertyRelative(ModePath).enumValueIndex = (int)InteractionFilterMode.Tags;
            entry.FindPropertyRelative(CustomFilterPath).objectReferenceValue = null;
            entry.FindPropertyRelative(RequiredMatchPath).enumValueIndex = (int)InteractionTagMatch.Any;
            entry.FindPropertyRelative(ExcludedMatchPath).enumValueIndex = (int)InteractionTagMatch.Any;
            entry.FindPropertyRelative(RequiredPath).arraySize = 0;
            entry.FindPropertyRelative(ExcludedPath).arraySize = 0;
            return entry;
        }

        private static void WriteTags(SerializedProperty list, List<InteractionTag> tags)
        {
            list.arraySize = tags.Count;
            for (int i = 0; i < tags.Count; i++)
            {
                list.GetArrayElementAtIndex(i).objectReferenceValue = tags[i];
            }
        }

        #endregion

        #region Grab methods

        private static void WriteGrabMethods(SerializedProperty entry, GrabMethods methods)
        {
            var selected = new List<InteractionTag>();
            if (methods.HasFlag(GrabMethods.Near))
            {
                selected.Add(NearGrab);
            }
            if (methods.HasFlag(GrabMethods.Distance))
            {
                selected.Add(DistanceGrab);
            }
            if (methods.HasFlag(GrabMethods.Gaze))
            {
                selected.Add(GazeGrab);
            }
            WriteMethodTags(entry, IsGrabTag, selected);
        }

        public static void SetGrabMethods(Interactable interactable, GrabMethods methods)
        {
            PointableElementConnection connection = GetConnection(interactable);
            List<Entry> entries = ReadEntries(connection);
            int first = entries.FindIndex(entry => IsTaggedFor(entry, InteractionModality.Grab));
            if (first < 0)
            {
                return;
            }

            int undoGroup = BeginUndo("Change Grab Methods");
            GrabMethods added = methods & ~GetGrabMethods(interactable);
            using var serialized = new SerializedObject(connection);
            SerializedProperty list = serialized.FindProperty("_pointableElements");
            for (int i = entries.Count - 1; i >= first; i--)
            {
                Entry entry = entries[i];
                if (!IsTaggedFor(entry, InteractionModality.Grab))
                {
                    continue;
                }

                GrabMethods current = GetGrabMethods(entry);
                GrabMethods selected = (current & methods) | (i == first ? added : GrabMethods.None);
                if (selected == current)
                {
                    continue;
                }

                SerializedProperty property = list.GetArrayElementAtIndex(i);
                if (selected == GrabMethods.None)
                {
                    ClearEntryTags(list, property, entry, i);
                }
                else
                {
                    WriteGrabMethods(property, selected);
                }
            }
            serialized.ApplyModifiedProperties();
            RemoveUnusedSetup(interactable);
            EndUndo(undoGroup);
        }

        #endregion

        #region Distance pointing methods

        private static void SetPointingMethods(Interactable interactable, InteractionModality category, PointingMethods methods)
        {
            PointableElementConnection connection = GetConnection(interactable);
            List<Entry> entries = ReadEntries(connection);
            int first = entries.FindIndex(entry => IsTaggedFor(entry, category));
            if (first < 0)
            {
                return;
            }

            PointingMethods added = methods & ~GetPointingSelection(interactable, category);
            using var serialized = new SerializedObject(connection);
            SerializedProperty list = serialized.FindProperty("_pointableElements");
            for (int i = entries.Count - 1; i >= first; i--)
            {
                Entry entry = entries[i];
                if (!IsTaggedFor(entry, category))
                {
                    continue;
                }

                PointingMethods current = GetPointingMethods(entry);
                PointingMethods selected = (current & methods) | (i == first ? added : PointingMethods.None);
                if (selected == current)
                {
                    continue;
                }

                SerializedProperty property = list.GetArrayElementAtIndex(i);
                if (selected == PointingMethods.None)
                {
                    RemovePointingTags(list, property, entry, i, category);
                    continue;
                }

                WritePointingMethods(property, selected);
                if (IsPendingReceiver(entry))
                {
                    BlockPendingReceiver(property);
                }
            }
            serialized.ApplyModifiedProperties();
        }

        private static void WritePointingMethods(SerializedProperty entry, PointingMethods methods)
        {
            var selected = new List<InteractionTag>();
            if (methods.HasFlag(PointingMethods.Ray))
            {
                selected.Add(RayPointing);
            }
            if (methods.HasFlag(PointingMethods.Gaze))
            {
                selected.Add(GazePointing);
            }
            WriteMethodTags(entry, IsDistancePointingTag, selected);
        }

        private static void WriteMethodTags(SerializedProperty entry, Func<InteractionTag, bool> isMethodTag,
            List<InteractionTag> selected)
        {
            SerializedProperty required = entry.FindPropertyRelative(RequiredPath);
            SerializedProperty excluded = entry.FindPropertyRelative(ExcludedPath);
            entry.FindPropertyRelative(ModePath).enumValueIndex = (int)InteractionFilterMode.Tags;
            entry.FindPropertyRelative(RequiredMatchPath).enumValueIndex = (int)InteractionTagMatch.Any;
            WriteTags(required, ReadTags(required).Where(tag => !isMethodTag(tag)).Concat(selected).ToList());
            WriteTags(excluded, ReadTags(excluded).Where(tag => !isMethodTag(tag)).ToList());
        }

        #endregion

        #region Element choice

        /// <summary>
        /// Points the modality's entry at <paramref name="element"/>. For Ray and Poke, this is the
        /// entry they share when they share an element.
        /// </summary>
        public static void SetElement(Interactable interactable, InteractionModality modality, Object element)
        {
            if (element == null || !AcceptsReceiver(modality, element))
            {
                return;
            }
            CompleteCanvasMeshWiring(interactable, element);
            ConnectReceiver(interactable, modality, element, PointingMethods.RayAndGaze);
            if (modality == InteractionModality.Ray && Is3DPointingReceiver(element))
            {
                Complete3DPointingEvents(interactable);
            }
            RemoveUnusedSetup(interactable);
        }

        private static void ConnectReceiver(Interactable interactable, InteractionModality modality, Object element,
            PointingMethods distanceMethods, bool pending = false)
        {
            if (!pending)
            {
                EnableReceiver(element);
            }
            PointableElementConnection connection = GetConnection(interactable);
            List<Entry> entries = ReadEntries(connection);
            int index = entries.FindIndex(entry => IsTaggedFor(entry, modality) && Receiver(entry) != null);
            if (index < 0)
            {
                index = entries.FindIndex(entry => IsTaggedFor(entry, modality));
            }
            if (index < 0)
            {
                AddToEntry(interactable, modality, element, distanceMethods, pending);
                return;
            }

            using var so = new SerializedObject(connection);
            SerializedProperty list = so.FindProperty("_pointableElements");
            SerializedProperty property = list.GetArrayElementAtIndex(index);
            Entry previous = entries[index];
            bool splitPointing = modality == InteractionModality.CanvasRay && IsTaggedFor(previous, InteractionModality.Poke) &&
                !AcceptsReceiver(InteractionModality.Poke, element);
            if (splitPointing)
            {
                PointingMethods previousMethods = GetPointingMethods(previous);
                RemovePointingTags(list, property, previous, index, modality);
                so.ApplyModifiedProperties();
                AddToEntry(interactable, modality, element, previousMethods, pending: false);
                return;
            }
            property.FindPropertyRelative(ElementPath).objectReferenceValue = element;
            if (pending)
            {
                BlockPendingReceiver(property);
            }
            else if (IsPendingReceiver(previous))
            {
                WriteTags(property.FindPropertyRelative(ExcludedPath), previous.Excluded.Where(tag => !IsPointingTag(tag)).ToList());
            }
            so.ApplyModifiedProperties();
            if (previous.Element is PointableElement replaced && replaced != null && replaced != element)
            {
                RemoveUnusedReceivers(interactable, ReadEntries(connection), new[] { replaced });
            }
        }

        #endregion

        #region Turning off

        public static void TurnOff(Interactable interactable, InteractionModality modality) =>
            RemoveInteractions(interactable, modality);

        public static void RemoveInteractionEntries(Interactable interactable) =>
            RemoveInteractions(interactable, null);

        private static void RemoveInteractions(Interactable interactable, InteractionModality? modality, bool cleanUp = true)
        {
            int undoGroup = BeginUndo(modality.HasValue ? $"Turn Off {modality}" : "Remove Interaction Entries");
            var affected = modality.HasValue ? new[] { modality.Value } : (InteractionModality[])Enum.GetValues(typeof(InteractionModality));

            PointableElementConnection connection = GetConnection(interactable);
            if (connection != null)
            {
                using var so = new SerializedObject(connection);
                SerializedProperty list = so.FindProperty("_pointableElements");
                List<Entry> entries = ReadEntries(connection);
                for (int i = entries.Count - 1; i >= 0; i--)
                {
                    Entry entry = entries[i];
                    if (!affected.Any(item => IsTaggedFor(entry, item)) &&
                        (modality.HasValue || entry.Mode != InteractionFilterMode.Tags ||
                            !IsPointingEntry(entry) || !entry.Required.Any(IsPointingTag)))
                    {
                        continue;
                    }

                    if (!modality.HasValue)
                    {
                        list.DeleteArrayElementAtIndex(i);
                        continue;
                    }

                    SerializedProperty property = list.GetArrayElementAtIndex(i);
                    if (modality == InteractionModality.Grab)
                    {
                        ClearEntryTags(list, property, entry, i);
                    }
                    else
                    {
                        RemovePointingTags(list, property, entry, i, modality.Value);
                    }
                }
                so.ApplyModifiedProperties();
            }

            foreach (InteractionModality item in affected)
            {
                DismissAutoPick(interactable, item);
                DismissAutoPick(interactable, item, true);
                if (item != InteractionModality.Grab)
                {
                    SetSurfaceCleared(interactable, poke: item == InteractionModality.Poke, cleared: false);
                }
            }

            if (cleanUp)
            {
                RemoveUnusedSetup(interactable);
            }
            EndUndo(undoGroup);
        }

        private static void ClearEntryTags(SerializedProperty list, SerializedProperty property, Entry entry, int index)
        {
            if (Receiver(entry) == null)
            {
                list.DeleteArrayElementAtIndex(index);
                return;
            }

            property.FindPropertyRelative(RequiredPath).arraySize = 0;
            property.FindPropertyRelative(ExcludedPath).arraySize = 0;
            property.FindPropertyRelative(RequiredMatchPath).enumValueIndex = (int)InteractionTagMatch.Any;
            property.FindPropertyRelative(ExcludedMatchPath).enumValueIndex = (int)InteractionTagMatch.Any;
        }

        private static void RemovePointingTags(SerializedProperty list, SerializedProperty property, Entry entry, int index,
            InteractionModality modality)
        {
            entry.Required.RemoveAll(modality == InteractionModality.Poke ? tag => tag == Poke : IsDistancePointingTag);
            if (entry.Required.Count == 0)
            {
                ClearEntryTags(list, property, entry, index);
            }
            else
            {
                WriteTags(property.FindPropertyRelative(RequiredPath), entry.Required);
            }
        }

        #endregion

        private static bool CanCleanUp(Interactable interactable) =>
            !EditorApplication.isPlayingOrWillChangePlaymode && !EditorUtility.IsPersistent(interactable);

        private static bool IsManagedReceiver(PointableElement receiver)
        {
            Type type = receiver.GetType();
            return type == typeof(Grabbable) || type == typeof(PointableElement) || type == typeof(PointableCanvas) ||
                type == typeof(PointableCanvasMesh);
        }

        /// <summary>
        /// Enables <paramref name="element"/> and the receivers it forwards to, since lookups also find
        /// disabled ones.
        /// </summary>
        private static void EnableReceiver(Object element)
        {
            var chain = new HashSet<PointableElement>();
            RetainReceiver(chain, element);
            foreach (PointableElement receiver in chain)
            {
                Enable(receiver);
            }
        }

        /// <returns>True if <paramref name="component"/> was disabled.</returns>
        private static bool Enable(Behaviour component)
        {
            if (component.enabled)
            {
                return false;
            }
            Undo.RecordObject(component, "Enable Interaction Setup");
            component.enabled = true;
            return true;
        }

        /// <summary>
        /// Disables the receivers on the Interactable's GameObject that none of its entries use, and
        /// the event wrappers that point at them.
        /// </summary>
        private static void DisableUnusedReceivers(Interactable interactable, List<Entry> entries)
        {
            var used = new HashSet<PointableElement>();
            foreach (Entry entry in entries)
            {
                RetainReceiver(used, entry.Element);
            }

            bool IsUnused(PointableElement receiver) => receiver != null &&
                receiver.gameObject == interactable.gameObject && IsManagedReceiver(receiver) && !used.Contains(receiver);

            foreach (MonoBehaviour component in interactable.GetComponents<MonoBehaviour>())
            {
                bool unused = component is PointableElement receiver ? IsUnused(receiver)
                    : component is PointableUnityEventWrapper wrapper && wrapper.GetType() == typeof(PointableUnityEventWrapper) &&
                        IsUnused(GetReference<PointableElement>(wrapper, "_pointable"));
                if (unused && component.enabled)
                {
                    Undo.RecordObject(component, "Disable Unused Setup");
                    component.enabled = false;
                }
            }
        }

        /// <summary>
        /// Removes the entries, receivers, and setup components that no remaining interaction uses.
        /// </summary>
        public static void CleanUp(Interactable interactable) => RemoveUnusedSetup(interactable);

        private static void RemoveUnusedSetup(Interactable interactable)
        {
            if (!CanCleanUp(interactable))
            {
                return;
            }

            PointableElementConnection connection = GetConnection(interactable);
            List<Entry> entries = ReadEntries(connection);
            if (connection != null)
            {
                using var serialized = new SerializedObject(connection);
                SerializedProperty list = serialized.FindProperty("_pointableElements");
                for (int i = entries.Count - 1; i >= 0; i--)
                {
                    Entry entry = entries[i];
                    if (IsUnusedEntry(entry) || IsRedundantPlaceholder(entry, entries))
                    {
                        list.DeleteArrayElementAtIndex(i);
                        entries.RemoveAt(i);
                    }
                }
                serialized.ApplyModifiedProperties();
                if (entries.Count == 0 && connection.GetType() == typeof(PointableElementConnection))
                {
                    Undo.DestroyObjectImmediate(connection);
                }
            }

            RemoveUnusedReceivers(interactable, entries, interactable.GetComponents<PointableElement>(), sweepWrappers: true);
            DisableUnusedReceivers(interactable, entries);

            if (UsesCustomConnections(interactable, entries))
            {
                return;
            }

            if (!entries.Any(entry => IsTaggedFor(entry, InteractionModality.Grab)))
            {
                foreach (Type type in GrabComponentTypes)
                {
                    RemoveLocalComponents(interactable, type);
                }
            }
            if (!entries.Any(entry => IsTaggedFor(entry, InteractionModality.Poke)))
            {
                RemoveLocalComponents(interactable, typeof(PokeSetup));
            }
            if (!entries.Any(entry => IsTaggedFor(entry, InteractionModality.Ray) || IsTaggedFor(entry, InteractionModality.CanvasRay)))
            {
                RemoveLocalComponents(interactable, typeof(SurfaceConfig));
            }
            else if (interactable.TryGetComponent(out SurfaceConfig config) && config.GetType() == typeof(SurfaceConfig) &&
                !HasSurfaceConfigTarget(config, requireActive: false) && GetReference<ConecastableCanvas>(config, "_canvas") == null)
            {
                // Without a target it fails its Start assert; without the component, pointing hits the detection colliders.
                Undo.DestroyObjectImmediate(config);
            }
        }

        private static bool UsesCustomConnections(Interactable interactable, List<Entry> entries) =>
            interactable.TryGetComponent(out InteractableElementConnection _) || entries.Any(entry =>
                entry.Mode != InteractionFilterMode.Tags || entry.Required.Any(tag => !IsGrabTag(tag) && !IsPointingTag(tag)));

        private static bool IsUnusedEntry(Entry entry) => entry.Mode == InteractionFilterMode.Tags &&
            entry.Required.Count == 0 && entry.Excluded.Count == 0 &&
            (entry.Element == null || (entry.Element is PointableElement receiver && IsManagedReceiver(receiver)));

        private static bool IsRedundantPlaceholder(Entry entry, List<Entry> entries)
        {
            if (!IsPendingReceiver(entry) || entry.Required.Count == 0 || !entry.Required.All(IsPointingTag))
            {
                return false;
            }

            InteractionModality category = IsCanvasPointable(entry.Element) ? InteractionModality.CanvasRay : InteractionModality.Ray;
            return entry.Required.All(tag => entries.Any(other =>
                IsTaggedFor(other, tag == Poke ? InteractionModality.Poke : category) &&
                IsReceiverReady(Receiver(other), requireGraphicRaycaster: false) &&
                GetTagFilter(other).Passes(new InteractionTagList(tag))));
        }

        private static void RemoveLocalComponents(Interactable interactable, Type type)
        {
            foreach (Component component in interactable.GetComponents(type))
            {
                if (component.GetType() == type)
                {
                    Undo.DestroyObjectImmediate(component);
                }
            }
        }

        private static void RemoveUnusedReceivers(Interactable interactable, List<Entry> entries,
            IEnumerable<PointableElement> candidates, bool sweepWrappers = false)
        {
            if (!CanCleanUp(interactable))
            {
                return;
            }

            var retained = new HashSet<PointableElement>();
            foreach (Entry entry in entries)
            {
                RetainReceiver(retained, entry.Element);
            }
            var localConnections = new HashSet<PointableElement>(retained);
            PointableElement[] unused = candidates.Where(receiver => receiver != null &&
                receiver.gameObject == interactable.gameObject && IsManagedReceiver(receiver) && !retained.Contains(receiver)).ToArray();
            if (unused.Length > 0 && interactable.gameObject.scene.isLoaded)
            {
                RetainSharedReceivers(interactable, retained);
            }

            foreach (PointableUnityEventWrapper wrapper in interactable.GetComponents<PointableUnityEventWrapper>())
            {
                PointableElement receiver = GetReference<PointableElement>(wrapper, "_pointable");
                bool receiverInUse = receiver != null && (localConnections.Contains(receiver) ||
                    (receiver.gameObject == interactable.gameObject && retained.Contains(receiver)));
                if (wrapper.GetType() == typeof(PointableUnityEventWrapper) &&
                    (sweepWrappers || unused.Contains(receiver)) && !receiverInUse &&
                    (receiver == null || (IsManagedReceiver(receiver) && Is3DPointingReceiver(receiver))))
                {
                    Undo.DestroyObjectImmediate(wrapper);
                }
            }
            foreach (PointableElement receiver in unused)
            {
                if (!retained.Contains(receiver))
                {
                    Undo.DestroyObjectImmediate(receiver);
                }
            }
        }

        private static void RetainReceiver(HashSet<PointableElement> retained, Object element)
        {
            while (element is PointableElement receiver && receiver != null && retained.Add(receiver))
            {
                element = GetReference<Object>(receiver, "_forwardElement");
            }
        }

        private static void RetainSharedReceivers(Interactable interactable, HashSet<PointableElement> retained)
        {
            foreach (GameObject root in interactable.gameObject.scene.GetRootGameObjects())
            {
                foreach (var connection in root.GetComponentsInChildren<PointableElementConnection>(includeInactive: true))
                {
                    if (connection.gameObject != interactable.gameObject)
                    {
                        foreach (Entry entry in ReadEntries(connection))
                        {
                            RetainReceiver(retained, entry.Element);
                        }
                    }
                }
                foreach (var pointable in root.GetComponentsInChildren<PointableElement>(includeInactive: true))
                {
                    if (pointable.gameObject != interactable.gameObject || !IsManagedReceiver(pointable))
                    {
                        RetainReceiver(retained, pointable);
                    }
                }
                foreach (var wrapper in root.GetComponentsInChildren<PointableUnityEventWrapper>(includeInactive: true))
                {
                    if (wrapper.gameObject != interactable.gameObject || wrapper.GetType() != typeof(PointableUnityEventWrapper))
                    {
                        RetainReceiver(retained, GetReference<Object>(wrapper, "_pointable"));
                    }
                }
                foreach (var pointable in root.GetComponentsInChildren<FilteredPointable>(includeInactive: true))
                {
                    RetainReceiver(retained, GetReference<Object>(pointable, "_pointable"));
                }
            }
        }

        private static int BeginUndo(string name)
        {
            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName(name);
            return Undo.GetCurrentGroup();
        }

        private static void EndUndo(int group) => Undo.CollapseUndoOperations(group);
    }
}
