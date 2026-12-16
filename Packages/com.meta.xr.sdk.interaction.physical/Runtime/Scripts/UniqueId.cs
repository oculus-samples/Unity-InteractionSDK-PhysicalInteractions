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

namespace Meta.XR.Interaction
{
    /// <summary>
    /// Hands out ids that are unique within this process, and optionally lets an id be resolved back
    /// to the object it was created for.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Uniqueness.</b> Ids come from a single counter for the whole process. Each call to
    /// <see cref="Next()"/> or <see cref="Next(object)"/> returns a new id, and an id is never handed
    /// out twice, even after it is released. <see cref="NULL_ID"/> is never handed out and means "no
    /// id".
    /// </para>
    /// <para>
    /// <b>One object per id.</b> <see cref="Next(object)"/> creates an id and registers the given
    /// object under it in the same step. That is the only way to register an object, so an id refers
    /// to at most one object, and that object never changes. To find the object later, call
    /// <see cref="TryGetInstance{TInstance}"/> with the type you need, which can be the object's class
    /// or any interface it implements; for example, an <see cref="Interactor"/> can be found as an
    /// <see cref="Interactor"/> or as an <see cref="IInteractionTagSource"/> with the same id. Another
    /// object that needs an identity gets its own id. Data about an object belongs on that object, or
    /// in a dictionary keyed by the id owned by whoever needs the data, not in another registration.
    /// </para>
    /// <para>
    /// <b>Lifetime.</b> The registry holds objects weakly, so it never keeps an object alive. An object
    /// that registered itself should call <see cref="Release"/> with its id when it is destroyed. A
    /// lookup does not find an object that has been garbage collected or, for a Unity object, destroyed,
    /// even if it was never released. Entries for such objects are removed when found.
    /// </para>
    /// <para>
    /// <b>Process-local.</b> Ids mean nothing outside the process that created them: another process
    /// numbers its own objects from the same starting point, so the same number refers to unrelated
    /// objects there. Never send an id over the network, save it, or expect the same object to get the
    /// same id in another run or on another machine. Networked code should use the networking layer's
    /// own identity and map it to a local object, which has its own local id.
    /// </para>
    /// </remarks>
    public static class UniqueId
    {
        /// <summary>
        /// The id meaning "no id". Never returned by <see cref="Next()"/> or
        /// <see cref="Next(object)"/>, and never resolves to an object.
        /// </summary>
        public const ulong NULL_ID = 0;

        private static readonly object _lock = new object();
        private static ulong _nextId = 1;
        private static readonly Dictionary<ulong, WeakReference<object>> _instances =
            new Dictionary<ulong, WeakReference<object>>();
        private static readonly List<ulong> _deadIds = new List<ulong>();
        private static int _pruneThreshold = 64;

        /// <summary>
        /// Returns a new id that is not associated with any object. Use this when the id only needs to
        /// identify something, and nothing needs to find the object from the id.
        /// </summary>
        public static ulong Next()
        {
            lock (_lock)
            {
                return _nextId++;
            }
        }

        /// <summary>
        /// Returns a new id and registers <paramref name="instance"/> under it, so
        /// <see cref="TryGetInstance{TInstance}"/> can find the object from the id. Call
        /// <see cref="Release"/> with the id when the object is destroyed.
        /// </summary>
        /// <param name="instance">The object the id identifies. Normally the caller passes itself.</param>
        /// <exception cref="ArgumentNullException"><paramref name="instance"/> is null.</exception>
        public static ulong Next(object instance)
        {
            if (instance == null)
            {
                throw new ArgumentNullException(nameof(instance));
            }

            lock (_lock)
            {
                ulong id = _nextId++;
                _instances.Add(id, new WeakReference<object>(instance));
                if (_instances.Count >= _pruneThreshold)
                {
                    PruneCollected();
                    _pruneThreshold = Math.Max(64, _instances.Count * 2);
                }
                return id;
            }
        }

        /// <summary>
        /// Finds the object registered under <paramref name="id"/> by <see cref="Next(object)"/>, if it
        /// is still alive and is a <typeparamref name="TInstance"/>.
        /// </summary>
        /// <typeparam name="TInstance">
        /// The type to find the object as: its class, a base class, or an interface it implements.
        /// </typeparam>
        /// <returns>
        /// False if nothing was registered under the id, the id was released, the object has been
        /// garbage collected or, for a Unity object, destroyed, or the object is not a
        /// <typeparamref name="TInstance"/>.
        /// </returns>
        /// <remarks>
        /// For Unity objects the destroyed check uses Unity's own null comparison, so call this from
        /// the main thread when the registered object may be a Unity object.
        /// </remarks>
        public static bool TryGetInstance<TInstance>(ulong id, out TInstance instance)
        {
            object target = null;
            lock (_lock)
            {
                if (_instances.TryGetValue(id, out WeakReference<object> reference) &&
                    !reference.TryGetTarget(out target))
                {
                    _instances.Remove(id);
                }
            }

            if (target is UnityEngine.Object unityObject && unityObject == null)
            {
                Release(id);
                target = null;
            }

            if (target is TInstance typedInstance)
            {
                instance = typedInstance;
                return true;
            }

            instance = default;
            return false;
        }

        /// <summary>
        /// Removes the object registered under <paramref name="id"/>, if any, so lookups no longer find
        /// it. The id itself is never handed out again. Releasing an id with nothing registered under
        /// it does nothing.
        /// </summary>
        public static void Release(ulong id)
        {
            lock (_lock)
            {
                _instances.Remove(id);
            }
        }

        /// <summary>
        /// Removes entries whose objects have been garbage collected. Must be called inside the lock.
        /// </summary>
        private static void PruneCollected()
        {
            foreach (KeyValuePair<ulong, WeakReference<object>> entry in _instances)
            {
                if (!entry.Value.TryGetTarget(out _))
                {
                    _deadIds.Add(entry.Key);
                }
            }

            foreach (ulong id in _deadIds)
            {
                _instances.Remove(id);
            }

            _deadIds.Clear();
        }
    }
}
