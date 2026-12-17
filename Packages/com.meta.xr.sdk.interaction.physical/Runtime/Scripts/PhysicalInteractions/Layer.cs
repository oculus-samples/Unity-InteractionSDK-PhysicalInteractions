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
using UnityEngine;

namespace Meta.XR.Interaction.PhysicalInteractions
{
    /// <summary>
    /// A Unity layer index, serialized as a layer dropdown rather than a bare integer.
    /// </summary>
    /// <remarks>
    /// Converts implicitly to <see cref="int"/> so it can be assigned straight to
    /// <see cref="GameObject.layer"/>, and exposes <see cref="Mask"/> for the physics APIs that
    /// want a bitmask instead.
    /// </remarks>
    [Serializable]
    public struct Layer : IEquatable<Layer>
    {
        [SerializeField]
        [Tooltip("Unity layer index, 0 to 31.")]
        private int _index;

        public Layer(int index)
        {
            _index = index;
        }

        public Layer(string name)
        {
            _index = LayerMask.NameToLayer(name);
        }

        /// <summary>
        /// The zero-based layer index, 0 to 31.
        /// </summary>
        public int Index => _index;

        /// <summary>
        /// This layer as a single-bit mask, for the physics APIs that take one.
        /// </summary>
        public int Mask => 1 << _index;

        public string Name
        {
            get => LayerMask.LayerToName(_index);
            set => _index = LayerMask.NameToLayer(value);
        }

        public static implicit operator int(Layer layer) => layer._index;

        public static implicit operator Layer(int index) => new Layer(index);

        public bool Equals(Layer other) => _index == other._index;

        public override bool Equals(object obj) => obj is Layer other && Equals(other);

        public override int GetHashCode() => _index;

        public override string ToString() => $"Layer({_index}: {Name})";

        public static bool operator ==(Layer left, Layer right) => left.Equals(right);

        public static bool operator !=(Layer left, Layer right) => !left.Equals(right);
    }
}
