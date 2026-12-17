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
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.Pool;

namespace Meta.XR.Interaction.Detectors
{
    /// <summary>
    /// Resolves between physics colliders and <see cref="Interactable"/>s. A collider resolves to
    /// an Interactable when its own GameObject, or the GameObject of its attached Rigidbody, holds
    /// either that Interactable or an enabled <see cref="InteractableRef"/> pointing at it.
    /// <see cref="ResolveInteractableToColliders"/> is the inverse of
    /// <see cref="ResolveColliderToInteractables"/>, and relies on enabled refs registering
    /// themselves here.
    /// </summary>
    public static class InteractableDetectionUtils
    {
        private sealed class ReferenceComparer : IEqualityComparer<Interactable>
        {
            public static readonly ReferenceComparer Instance = new();
            public bool Equals(Interactable x, Interactable y) => ReferenceEquals(x, y);
            public int GetHashCode(Interactable obj) => RuntimeHelpers.GetHashCode(obj);
        }

        // Keyed by reference: UnityEngine.Object equality treats all destroyed objects as equal.
        private static readonly Dictionary<Interactable, List<InteractableRef>> _refsByInteractable =
            new(ReferenceComparer.Instance);

        internal static void Register(InteractableRef interactableRef, Interactable interactable)
        {
            if (!_refsByInteractable.TryGetValue(interactable, out var refs))
            {
                refs = ListPool<InteractableRef>.Get();
                _refsByInteractable.Add(interactable, refs);
            }

            if (IndexOfReference(refs, interactableRef) < 0)
            {
                refs.Add(interactableRef);
            }
        }

        internal static void Unregister(InteractableRef interactableRef, Interactable interactable)
        {
            if (!_refsByInteractable.TryGetValue(interactable, out var refs))
            {
                return;
            }

            int index = IndexOfReference(refs, interactableRef);
            if (index >= 0)
            {
                refs.RemoveAt(index);
            }

            if (refs.Count == 0)
            {
                _refsByInteractable.Remove(interactable);
                ListPool<InteractableRef>.Release(refs);
            }
        }

        private static int IndexOfReference(List<InteractableRef> refs, InteractableRef interactableRef)
        {
            for (int i = 0; i < refs.Count; i++)
            {
                if (ReferenceEquals(refs[i], interactableRef))
                {
                    return i;
                }
            }
            return -1;
        }

        /// <summary>
        /// Adds every enabled collider that resolves to <paramref name="interactable"/> to
        /// <paramref name="results"/>, without duplicates. Returns true if any were added.
        /// </summary>
        public static bool ResolveInteractableToColliders(Interactable interactable, IList<Collider> results)
        {
            if (interactable == null)
            {
                return false;
            }

            HashSetPool<Collider>.Get(out var seen);
            ListPool<Collider>.Get(out var buffer);
            try
            {
                for (int i = 0; i < results.Count; i++)
                {
                    seen.Add(results[i]);
                }

                int initialCount = results.Count;
                AddLinkedColliders(interactable.gameObject, seen, buffer, results);
                if (_refsByInteractable.TryGetValue(interactable, out var refs))
                {
                    foreach (InteractableRef interactableRef in refs)
                    {
                        if (interactableRef != null)
                        {
                            AddLinkedColliders(interactableRef.gameObject, seen, buffer, results);
                        }
                    }
                }
                return results.Count > initialCount;
            }
            finally
            {
                ListPool<Collider>.Release(buffer);
                HashSetPool<Collider>.Release(seen);
            }
        }

        /// <summary>
        /// Adds the colliders that resolve through <paramref name="owner"/>: those on the
        /// GameObject itself, and, if it has a Rigidbody, every collider attached to that Rigidbody.
        /// </summary>
        private static void AddLinkedColliders(GameObject owner, HashSet<Collider> seen,
            List<Collider> buffer, IList<Collider> results)
        {
            buffer.Clear();
            GetCollidersOnObject(owner, buffer);
            if (owner.TryGetComponent(out Rigidbody rigidbody))
            {
                GetRigidbodyColliders(rigidbody, buffer);
            }

            foreach (Collider collider in buffer)
            {
                if (seen.Add(collider))
                {
                    results.Add(collider);
                }
            }
        }

        /// <summary>
        /// Adds the enabled <see cref="InteractableRef"/>s that point at
        /// <paramref name="interactable"/> to <paramref name="results"/>.
        /// </summary>
        internal static void GetRegisteredRefs(Interactable interactable, List<InteractableRef> results)
        {
            if (interactable != null && _refsByInteractable.TryGetValue(interactable, out var refs))
            {
                foreach (InteractableRef interactableRef in refs)
                {
                    if (interactableRef != null)
                    {
                        results.Add(interactableRef);
                    }
                }
            }
        }

        /// <summary>Adds the enabled, active colliders on <paramref name="owner"/> itself.</summary>
        internal static void GetCollidersOnObject(GameObject owner, List<Collider> results)
        {
            ListPool<Collider>.Get(out var colliders);
            owner.GetComponents(colliders);
            foreach (Collider collider in colliders)
            {
                if (collider.enabled && collider.gameObject.activeInHierarchy)
                {
                    results.Add(collider);
                }
            }
            ListPool<Collider>.Release(colliders);
        }

        /// <summary>Adds the enabled, active colliders attached to <paramref name="rigidbody"/>.</summary>
        internal static void GetRigidbodyColliders(Rigidbody rigidbody, List<Collider> results)
        {
            ListPool<Collider>.Get(out var colliders);
            rigidbody.GetComponentsInChildren(false, colliders);
            foreach (Collider collider in colliders)
            {
                if (collider.enabled && collider.attachedRigidbody == rigidbody)
                {
                    results.Add(collider);
                }
            }
            ListPool<Collider>.Release(colliders);
        }

        public static bool ResolveColliderToInteractables(Collider collider, HashSet<Interactable> results)
        {
            bool FindFromComponent(Component component)
            {
                if (component == null)
                    return false;

                ListPool<Component>.Get(out var componentsOnObject);

                bool anyFound = false;
                component.GetComponents(componentsOnObject);

                foreach (var componentOnObject in componentsOnObject)
                {
                    if (componentOnObject is Interactable interactable)
                    {
                        // Interactable serves as its own reference
                        results.Add(interactable);
                        anyFound = true;
                    }
                    else if (componentOnObject is InteractableRef interactableRef
                        && interactableRef.isActiveAndEnabled)
                    {
                        var refInteractable = interactableRef.GetInteractable();
                        if (refInteractable != null)
                        {
                            anyFound = true;
                            results.Add(refInteractable);
                        }
                    }
                }

                ListPool<Component>.Release(componentsOnObject);
                return anyFound;
            }

            bool result =
                FindFromComponent(collider.attachedRigidbody) |
                FindFromComponent(collider);

            return result;
        }
    }
}
