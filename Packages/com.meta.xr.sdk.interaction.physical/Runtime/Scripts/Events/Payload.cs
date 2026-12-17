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

using System.Threading;
using UnityEngine.Pool;

namespace Meta.XR.Interaction.Events
{
    /// <summary>
    /// Non-generic base for typed data attached to an <see cref="InteractionEvent"/>. An event holds
    /// its payloads as a list of this base type and calls <see cref="Release"/> on each when released.
    /// </summary>
    /// <remarks>
    /// Concrete payloads should derive from <see cref="Payload{TSelf}"/> (which supplies the pool and
    /// per-type id), not from this type directly. Payloads are reference types because they are
    /// pooled; each concrete type is pooled independently.
    /// </remarks>
    public abstract class Payload
    {
        /// <summary>
        /// Rents and returns an independent copy of this payload from its type-specific pool.
        /// </summary>
        internal abstract Payload Clone();

        /// <summary>
        /// Clears reusable state and returns this payload to its type-specific pool. Concrete payloads
        /// must clear their fields before invoking the <see cref="Payload{TSelf}"/> implementation.
        /// </summary>
        internal abstract void Release();
    }

    /// <summary>
    /// Base class for concrete payloads. Supplies the per-type plumbing via the curiously-recurring
    /// type parameter: a stable <see cref="TypeId"/>, a private object pool, and the pooling
    /// lifecycle. Concrete payloads implement <see cref="CopyTo"/> to copy their state and override
    /// <see cref="Payload.Release"/> to clear their fields before invoking this base implementation
    /// to return themselves to the pool.
    /// </summary>
    /// <typeparam name="TSelf">The concrete payload type deriving from this base.</typeparam>
    public abstract class Payload<TSelf> : Payload where TSelf : Payload<TSelf>, new()
    {
        private static readonly ObjectPool<TSelf> _pool =
            new ObjectPool<TSelf>(createFunc: () => new TSelf(), defaultCapacity: 16);

        /// <summary>
        /// The 0-based, process-wide unique id for payload type <typeparamref name="TSelf"/>. Stable
        /// for the lifetime of the process and distinct from every other payload type's id; used by
        /// <see cref="InteractionEvent"/> to build its payload-presence bitmask.
        /// </summary>
        internal static readonly int TypeId = PayloadTypeIdCounter.Next();

        /// <summary>Acquires a payload of type <typeparamref name="TSelf"/> from the pool.</summary>
        internal static TSelf Rent()
        {
            return _pool.Get();
        }

        /// <summary>
        /// Copies all payload data into <paramref name="target"/>. Implementations must create
        /// independent copies of mutable reference-owned data; direct assignment is sufficient for
        /// value types and immutable references.
        /// </summary>
        /// <param name="target">A newly rented payload to populate.</param>
        protected abstract void CopyTo(TSelf target);

        /// <inheritdoc/>
        internal override Payload Clone()
        {
            TSelf clone = Rent();
            try
            {
                CopyTo(clone);
                return clone;
            }
            catch
            {
                clone.Release();
                throw;
            }
        }

        /// <inheritdoc/>
        internal override void Release()
        {
            _pool.Release((TSelf)this);
        }
    }

    /// <summary>
    /// Thread-safe monotonic counter that hands out the ids consumed by <see cref="Payload{TSelf}.TypeId"/>.
    /// </summary>
    internal static class PayloadTypeIdCounter
    {
        private static int _counter = -1;

        /// <summary>Returns the next 0-based id in a thread-safe manner.</summary>
        internal static int Next()
        {
            return Interlocked.Increment(ref _counter);
        }
    }
}
