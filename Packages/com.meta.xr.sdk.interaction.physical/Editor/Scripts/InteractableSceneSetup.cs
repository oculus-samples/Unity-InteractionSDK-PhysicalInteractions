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

using Oculus.Interaction;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Meta.XR.Interaction.Editor
{
    internal static class InteractableSceneSetup
    {
        private const string RigPath = "Packages/com.meta.xr.sdk.interaction.physical/Runtime/Prefabs/Interaction/UnityXRCameraRig.prefab";
        private const string InteractorsPath = "_interactors";
        private const string LeftGroupPath = "InteractionSDK/Processing/Interactors/InteractorsLeft";
        private const string RightGroupPath = "InteractionSDK/Processing/Interactors/InteractorsRight";

        public static bool CanEditScene(Interactable interactable) =>
            !EditorApplication.isPlayingOrWillChangePlaymode && !EditorUtility.IsPersistent(interactable) &&
            interactable.gameObject.scene.isLoaded && !EditorSceneManager.IsPreviewScene(interactable.gameObject.scene);

        public static (string Label, Func<GameObject> Apply) GetCanvasFix(Interactable interactable)
        {
            if (!CanEditScene(interactable))
            {
                return default;
            }

            PointableCanvasModule[] modules = FindSceneComponents<PointableCanvasModule>();
            if (modules.Length > 1)
            {
                return ("The loaded scenes have multiple Pointable Canvas Modules. Keep just one active setup.", null);
            }

            EventSystem[] systems = FindSceneComponents<EventSystem>();
            EventSystem[] active = systems.Where(system => system.isActiveAndEnabled).ToArray();
            if (active.Length == 1 && modules.Length == 1 && modules[0].isActiveAndEnabled &&
                modules[0].gameObject == active[0].gameObject)
            {
                return default;
            }

            if (active.Length == 1 && active[0].gameObject.scene == interactable.gameObject.scene)
            {
                EventSystem system = active[0];
                string otherInputs = ActiveInputModules(system);
                if (modules.Length == 0)
                {
                    return ($"Add the Pointable Canvas Module to '{system.name}'.{otherInputs}",
                        () => Undo.AddComponent<PointableCanvasModule>(system.gameObject).gameObject);
                }
                if (modules.Length == 1 && modules[0].gameObject == system.gameObject)
                {
                    PointableCanvasModule module = modules[0];
                    GameObject EnableModule()
                    {
                        Undo.RecordObject(module, "Enable Pointable Canvas Module");
                        module.enabled = true;
                        PrefabUtility.RecordPrefabInstancePropertyModifications(module);
                        return null;
                    }
                    return ($"Enable the Pointable Canvas Module on '{system.name}'." +
                        (module.ExclusiveMode ? otherInputs : string.Empty), EnableModule);
                }
            }
            if (systems.Length == 0 && modules.Length == 0)
            {
                Scene scene = interactable.gameObject.scene;
                GameObject CreateEventSystem()
                {
                    var gameObject = new GameObject("Pointable Canvas Event System");
                    SceneManager.MoveGameObjectToScene(gameObject, scene);
                    Undo.RegisterCreatedObjectUndo(gameObject, "Create Pointable Canvas Event System");
                    Undo.AddComponent<EventSystem>(gameObject);
                    Undo.AddComponent<PointableCanvasModule>(gameObject);
                    return gameObject;
                }
                return ($"Add an Event System with a Pointable Canvas Module to '{scene.name}'.", CreateEventSystem);
            }
            return ("Use one active Event System with an enabled Pointable Canvas Module in the loaded scenes.", null);
        }

        private static string ActiveInputModules(EventSystem system)
        {
            string[] names = system.GetComponents<BaseInputModule>()
                .Where(module => module is not PointableCanvasModule && module.isActiveAndEnabled)
                .Select(module => ObjectNames.NicifyVariableName(module.GetType().Name)).ToArray();
            return names.Length == 0 ? string.Empty : $" In Play Mode it will disable {string.Join(", ", names)}.";
        }

        private static T[] FindSceneComponents<T>() where T : Component =>
            Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(component => !EditorSceneManager.IsPreviewScene(component.gameObject.scene)).ToArray();

        public static IEnumerable<(InteractionModality? Modality, SetupValidationGroup Group, string Message)>
            GetRigWarnings(Interactable interactable, GrabMethods grab, PointingMethods pointing)
        {
            bool hasGrab = grab != GrabMethods.None;
            bool hasPointing = pointing != PointingMethods.None;
            if ((!hasGrab && !hasPointing) || !CanEditScene(interactable))
            {
                yield break;
            }
            InteractionModality? sharedModality = hasGrab != hasPointing
                ? (hasGrab ? InteractionModality.Grab : InteractionModality.Ray)
                : null;

            Transform[] rigs = FindSceneComponents<BestHoverInteractorGroup>()
                .Where(group => group.isActiveAndEnabled && group.gameObject.scene == interactable.gameObject.scene)
                .Select(group => group.transform.parent?.parent?.parent?.parent)
                .Where(root => root != null && root.Find(LeftGroupPath) != null && root.Find(RightGroupPath) != null)
                .Distinct().ToArray();
            if (rigs.Length != 1)
            {
                yield return (sharedModality, SetupValidationGroup.Shared,
                    rigs.Length == 0 ? "No compatible v2 rig was found. Check that the rig has the required interactors."
                    : "Multiple compatible v2 rigs are present. Check the interactors on the intended rig.");
                yield break;
            }

            GameObject template = AssetDatabase.LoadAssetAtPath<GameObject>(RigPath);
            if (template == null)
            {
                yield return (sharedModality, SetupValidationGroup.Shared, "The bundled v2 rig prefab could not be found.");
                yield break;
            }

            Transform rig = rigs[0];
            foreach (string path in new[] { LeftGroupPath, RightGroupPath })
            {
                string hand = path == LeftGroupPath ? "left" : "right";
                var group = rig.Find(path).GetComponent<BestHoverInteractorGroup>();
                var templateGroup = template.transform.Find(path)?.GetComponent<BestHoverInteractorGroup>();
                if (group == null || !group.isActiveAndEnabled)
                {
                    yield return (sharedModality, SetupValidationGroup.Shared,
                        $"The {hand}-hand interactor group on '{rig.name}' is missing or disabled.");
                    continue;
                }
                if (templateGroup == null)
                {
                    yield return (sharedModality, SetupValidationGroup.Shared,
                        $"The bundled v2 rig is missing its {hand}-hand interactor group.");
                    continue;
                }

                Interactor[] registered = ReadInteractors(group);
                Interactor[] installed = group.GetComponentsInChildren<Interactor>(true);
                foreach (Interactor source in ReadInteractors(templateGroup))
                {
                    var (modality, validationGroup) = GetRequiredMethod(source, grab, pointing);
                    if (!modality.HasValue)
                    {
                        continue;
                    }

                    if (registered.Any(candidate => candidate.isActiveAndEnabled && MatchesInteractor(source, candidate)))
                    {
                        continue;
                    }

                    Interactor[] matching = installed.Concat(registered)
                        .Where(candidate => MatchesInteractor(source, candidate)).ToArray();
                    string issue = matching.Length == 0 ? "missing" :
                        matching.Any(candidate => candidate.isActiveAndEnabled) ? "unregistered" : "disabled";
                    yield return (modality, validationGroup,
                        $"'{source.name}' is {issue} for the {hand} hand on '{rig.name}'. The interaction won't work for that hand.");
                }
            }
        }

        private static (InteractionModality? Modality, SetupValidationGroup Group) GetRequiredMethod(
            Interactor interactor, GrabMethods grab, PointingMethods pointing) =>
            interactor.name switch
            {
                "HandGrabInteractor" when grab.HasFlag(GrabMethods.Near) =>
                    (InteractionModality.Grab, SetupValidationGroup.NearGrab),
                "DistanceHandGrabInteractor" when grab.HasFlag(GrabMethods.Distance) =>
                    (InteractionModality.Grab, SetupValidationGroup.DistanceGrab),
                "GazeHandGrabInteractor" when grab.HasFlag(GrabMethods.Gaze) =>
                    (InteractionModality.Grab, SetupValidationGroup.GazeGrab),
                "HandPokeInteractor" when pointing.HasFlag(PointingMethods.Poke) =>
                    (InteractionModality.Ray, SetupValidationGroup.Poke),
                "RayInteractor" when pointing.HasFlag(PointingMethods.Ray) =>
                    (InteractionModality.Ray, SetupValidationGroup.Ray),
                "GazeInteractor" when pointing.HasFlag(PointingMethods.Gaze) =>
                    (InteractionModality.Ray, SetupValidationGroup.Gaze),
                _ => default,
            };

        private static bool MatchesInteractor(Interactor source, Interactor candidate)
        {
            if (candidate == null || source.GetType() != candidate.GetType())
            {
                return false;
            }
            for (int index = 0; index < source.Tags.Count; index++)
            {
                InteractionTag tag = source.Tags[index];
                if (tag != null && !candidate.Tags.Contains(tag))
                {
                    return false;
                }
            }
            return true;
        }

        private static Interactor[] ReadInteractors(BestHoverInteractorGroup group)
        {
            using var serialized = new SerializedObject(group);
            SerializedProperty entries = serialized.FindProperty(InteractorsPath);
            return Enumerable.Range(0, entries.arraySize)
                .Select(i => entries.GetArrayElementAtIndex(i).objectReferenceValue as Interactor)
                .Where(interactor => interactor != null).ToArray();
        }

    }
}
