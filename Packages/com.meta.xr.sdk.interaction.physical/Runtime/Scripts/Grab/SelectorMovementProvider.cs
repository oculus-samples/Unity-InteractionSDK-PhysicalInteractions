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
using Oculus.Interaction;
using UnityEngine;

namespace Meta.XR.Interaction.Grab
{
    /// <summary>
    /// Selects a movement provider and creates movements without owning their lifecycle.
    /// </summary>
    [Serializable]
    public class SelectorMovementProvider : IMovementProvider
    {
        public enum MovementType
        {
            /// <summary>Leaves the payload target unchanged.</summary>
            None,
            /// <summary>Interpolates the delivered target toward the grab origin.</summary>
            MoveCloser,
            /// <summary>Starts at the object's current position, then follows the grab motion.</summary>
            MoveInPlace,
            /// <summary>Preserves the object's pose relative to the grab.</summary>
            KeepOffset,
            /// <summary>Uses a caller-provided movement implementation to resolve the target.</summary>
            Custom,
        }

        [Tooltip("The movement strategy applied to grabbed objects.")]
        [SerializeField]
        private MovementType _movementType = MovementType.MoveCloser;

        [Tooltip("Custom movement provider used when MovementType is set to Custom.")]
        [SerializeField]
        [ConditionalHide(nameof(_movementType), MovementType.Custom, ConditionalHideAttribute.DisplayMode.ShowIfTrue)]
        [Interface(typeof(IMovementProvider))]
        private UnityEngine.Object _customMovementProvider;

        [NonSerialized]
        private IMovementProvider _injectedMovementProvider;

        public SelectorMovementProvider(MovementType movementType = MovementType.MoveCloser,
            IMovementProvider customMovementProvider = null)
        {
            _movementType = movementType;
            _customMovementProvider = customMovementProvider as UnityEngine.Object;
            _injectedMovementProvider = customMovementProvider;
        }

        /// <summary>The configured movement strategy.</summary>
        public MovementType Type
        {
            get => _movementType;
            set => _movementType = value;
        }

        /// <summary>
        /// Resolves serialized providers without depending on Unity lifecycle ordering.
        /// Assigning a provider selects the Custom movement type.
        /// </summary>
        public IMovementProvider CustomMovementProvider
        {
            get => _injectedMovementProvider ?? _customMovementProvider as IMovementProvider;
            set
            {
                _movementType = MovementType.Custom;
                _customMovementProvider = value as UnityEngine.Object;
                _injectedMovementProvider = value;
            }
        }

        /// <summary>
        /// Creates a movement for one grab. Custom providers must return independent instances.
        /// Returns null for None or a missing custom provider.
        /// </summary>
        public IMovement CreateMovement()
        {
            switch (_movementType)
            {
                case MovementType.MoveInPlace:
                    return new MoveRelativeToTarget();
                case MovementType.KeepOffset:
                    return new MoveFromTargetAtAnchor();
                case MovementType.MoveCloser:
                    return new MoveTowardsTarget(PoseTravelData.FAST);
                case MovementType.Custom:
                    return CustomMovementProvider?.CreateMovement();
                case MovementType.None:
                default:
                    return null;
            }
        }
    }
}
