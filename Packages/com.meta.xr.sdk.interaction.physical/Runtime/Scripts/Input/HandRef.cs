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

namespace Meta.XR.Interaction.Input
{
    /// <summary>
    /// Forwards its <see cref="IHand"/> implementation to another <see cref="IHand"/>.
    /// </summary>
    /// <remarks>
    /// Lets a prefab depend on a hand that lives outside it: components inside the prefab
    /// reference this, and whoever instantiates the prefab points it at the real hand. Without
    /// the indirection every hand-referencing component in every instance would need wiring.
    /// </remarks>
    public class HandRef : MonoBehaviour, IHand, IActiveState
    {
        [SerializeField, Interface(typeof(IHand))]
        [Tooltip("The hand to forward to.")]
        private UnityEngine.Object _hand;

        /// <summary>
        /// An injected hand that is not a <see cref="UnityEngine.Object"/>, and so cannot be serialized.
        /// </summary>
        private IHand _injectedHand;

        private IHand Hand => _injectedHand ?? _hand as IHand;

        public Transform TrackingSpace => Hand?.TrackingSpace;

        public HandData HandData => Hand?.HandData;

        public event Action WhenHandUpdated
        {
            add => Hand.WhenHandUpdated += value;
            remove => Hand.WhenHandUpdated -= value;
        }

        /// <summary>
        /// True while the underlying hand has a tracked skeleton.
        /// </summary>
        public bool Active => this.HasSkeleton();

        protected virtual void Start()
        {
            this.AssertField(Hand, nameof(_hand));
        }

        #region Inject

        public void InjectAllHandRef(IHand hand)
        {
            InjectHand(hand);
        }

        public void InjectHand(IHand hand)
        {
            _hand = hand as UnityEngine.Object;
            _injectedHand = _hand == null ? hand : null;
        }

        #endregion
    }
}
