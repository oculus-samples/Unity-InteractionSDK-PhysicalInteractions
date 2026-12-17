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
using System.Runtime.CompilerServices;
using System.Text;
using UnityEngine;
using UnityEngine.Pool;

namespace Meta.XR.Interaction.Events
{
    /// <summary>
    /// A pooled, reference-counted event that carries zero or more strongly-typed
    /// <see cref="Payload"/>s. A <see cref="ulong"/> bitmask enables <b>O(1)</b> payload-type
    /// presence checks via <see cref="Has{T}"/>, so subscribers can cheaply discard events they do
    /// not care about every frame.
    /// </summary>
    /// <remarks>
    /// Instances are acquired via <see cref="Rent"/> at reference count 1 and returned to the pool
    /// when the count reaches 0 (see <see cref="Release"/>). A subscriber that needs the event beyond
    /// the synchronous dispatch callback must call <see cref="Retain"/> and later <see cref="Release"/>.
    /// This type assumes single-threaded (main-thread) use.
    /// </remarks>
    public sealed class InteractionEvent : IDisposable
    {
        /// <summary>Bit index used as a sentinel for all payload types whose id is >= 63.</summary>
        private const int OverflowBit = 63;

        private static readonly ObjectPool<InteractionEvent> _pool =
            new ObjectPool<InteractionEvent>(
                createFunc: () => new InteractionEvent(),
                defaultCapacity: 16);

        private ulong _flags;
        private readonly List<Payload> _payloads = new List<Payload>();
        private int _refCount;
        private HashSet<int> _overflowTypeIds;

        private InteractionEvent() { }

        /// <summary>
        /// Identity of the original emitter. Connectors and routers preserve this value unchanged.
        /// </summary>
        public ulong SourceId { get; private set; }

#if UNITY_EDITOR || DEBUG || UNITY_ENABLE_CHECKS
        ~InteractionEvent()
        {
            if (_refCount <= 0)
            {
                return;
            }

            var payloadTypes = new StringBuilder();
            for (int i = 0; i < _payloads.Count; i++)
            {
                if (i > 0)
                {
                    payloadTypes.Append(", ");
                }
                payloadTypes.Append(_payloads[i].GetType().Name);
            }

            Debug.LogError(
                $"InteractionEvent from source {SourceId} was garbage collected with reference count " +
                $"{_refCount}. Payloads: [{payloadTypes}]. Ensure every rented event is released or dispatched.");
        }
#endif

        /// <summary>
        /// Acquires an event from the pool at reference count 1.
        /// </summary>
        /// <param name="sourceId">Identity of the original event emitter.</param>
        /// <returns>A pooled event with no payloads.</returns>
        public static InteractionEvent Rent(ulong sourceId)
        {
            InteractionEvent evt = _pool.Get();
            evt.SourceId = sourceId;
            evt._refCount = 1;
            return evt;
        }

        /// <summary>
        /// Creates an independently owned copy of this event with the same source and payload data.
        /// The returned event and its payloads are distinct pooled instances, acquired at reference
        /// count 1. The caller must balance ownership with <see cref="Release"/> or <see cref="Dispose"/>.
        /// </summary>
        /// <returns>An independently owned copy of this event.</returns>
        public InteractionEvent Clone()
        {
            InteractionEvent clone = Rent(SourceId);
            try
            {
                for (int i = 0; i < _payloads.Count; i++)
                {
                    clone._payloads.Add(_payloads[i].Clone());
                }

                clone._flags = _flags;
                if (_overflowTypeIds != null)
                {
                    clone._overflowTypeIds ??= new HashSet<int>();
                    clone._overflowTypeIds.UnionWith(_overflowTypeIds);
                }

                return clone;
            }
            catch
            {
                clone.Release();
                throw;
            }
        }

        /// <summary>
        /// Increments the reference count, keeping the event (and its payloads) alive beyond the
        /// current dispatch. Every <see cref="Retain"/> must be balanced by a <see cref="Release"/>.
        /// A released event cannot be retained again.
        /// </summary>
        /// <exception cref="InvalidOperationException">Thrown if the event has already been released.</exception>
        public void Retain()
        {
            if (_refCount <= 0)
            {
                throw new InvalidOperationException(
                    "InteractionEvent cannot be retained after it has been released.");
            }

            _refCount++;
        }

        /// <summary>
        /// Decrements the reference count. When it reaches 0, all payloads are returned to their
        /// pools and this event is returned to its pool.
        /// </summary>
        /// <exception cref="InvalidOperationException">Thrown if released more times than retained.</exception>
        public void Release()
        {
            _refCount--;
            if (_refCount > 0)
            {
                return;
            }

            if (_refCount < 0)
            {
                throw new InvalidOperationException(
                    "InteractionEvent released more times than it was retained.");
            }

            for (int i = 0; i < _payloads.Count; i++)
            {
                _payloads[i].Release();
            }

            _payloads.Clear();
            _flags = 0;
            _overflowTypeIds?.Clear();
            SourceId = default;
            _pool.Release(this);
        }

        /// <summary>
        /// Releases one reference to this event. Equivalent to <see cref="Release"/>.
        /// </summary>
        public void Dispose()
        {
            Release();
        }

        /// <summary>
        /// Adds a payload of type <typeparamref name="T"/> to this event and returns it for population.
        /// </summary>
        /// <typeparam name="T">The concrete payload type to add.</typeparam>
        /// <returns>The newly added, pooled payload instance.</returns>
        /// <exception cref="InvalidOperationException">
        /// Thrown if a payload of type <typeparamref name="T"/> is already present.
        /// </exception>
        public T Add<T>() where T : Payload<T>, new()
        {
            if (Has<T>())
            {
                throw new InvalidOperationException(
                    $"InteractionEvent already contains a payload of type {typeof(T).Name}.");
            }

            int id = Payload<T>.TypeId;
            if (id < OverflowBit)
            {
                _flags |= 1UL << id;
            }
            else
            {
                _flags |= 1UL << OverflowBit;
                _overflowTypeIds ??= new HashSet<int>();
                _overflowTypeIds.Add(id);
            }

            T payload = Payload<T>.Rent();
            _payloads.Add(payload);
            return payload;
        }

        /// <summary>
        /// Returns whether a payload of type <typeparamref name="T"/> is present. This is the fast
        /// path subscribers use to reject irrelevant events.
        /// </summary>
        /// <typeparam name="T">The concrete payload type to test for.</typeparam>
        /// <returns><c>true</c> if a payload of type <typeparamref name="T"/> is present.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool Has<T>() where T : Payload<T>, new()
        {
            return HasById(Payload<T>.TypeId);
        }

        /// <summary>
        /// Returns whether a payload with the given <paramref name="typeId"/> is present. This is the
        /// id-keyed counterpart of <see cref="Has{T}"/>, used by dispatch loops that iterate over
        /// subscriber ids without a static type.
        /// </summary>
        /// <param name="typeId">The payload type id, as produced by <see cref="Payload{TSelf}.TypeId"/>.</param>
        /// <returns><c>true</c> if a payload with the given id is present.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool HasById(int typeId)
        {
            if (typeId < OverflowBit)
            {
                return (_flags & (1UL << typeId)) != 0;
            }

            return (_flags & (1UL << OverflowBit)) != 0
                && _overflowTypeIds != null
                && _overflowTypeIds.Contains(typeId);
        }

        /// <summary>
        /// Attempts to retrieve the payload of type <typeparamref name="T"/> from this event.
        /// </summary>
        /// <typeparam name="T">The concrete payload type to retrieve.</typeparam>
        /// <param name="payload">The matching payload if present; otherwise <c>null</c>.</param>
        /// <returns><c>true</c> if a payload of type <typeparamref name="T"/> was found.</returns>
        public bool TryGet<T>(out T payload) where T : Payload<T>, new()
        {
            if (!Has<T>())
            {
                payload = null;
                return false;
            }

            for (int i = 0; i < _payloads.Count; i++)
            {
                if (_payloads[i] is T typed)
                {
                    payload = typed;
                    return true;
                }
            }

            payload = null;
            return false;
        }
    }
}
