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

using Meta.XR.Interaction.Input;
using Oculus.Interaction;
using UnityEngine;

namespace Meta.XR.Interaction.PhysicalInteractions
{
    /// <summary>
    /// Swaps a hand renderer's material based on physical-skeleton availability.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public class HandVisualMaterialSwapper : MonoBehaviour
    {
        [SerializeField, Interface(typeof(IHand))]
        [Tooltip("The IHand whose skeleton availability selects the physical hand material.")]
        private UnityEngine.Object _physicalHand;
        private IHand PhysicalHand { get; set; }

        [SerializeField]
        [Tooltip("The hand presentation renderer.")]
        private Renderer _renderer;

        [SerializeField]
        [Tooltip("The material used while the physical hand is unavailable.")]
        private Material _kinematicMaterial;

        [SerializeField]
        [Tooltip("The material used while the physical hand is available.")]
        private Material _physicalMaterial;

        private bool _started = false;

        public bool IsPresentingPhysicalHand => PhysicalHand.HasSkeleton();

        protected virtual void Awake()
        {
            if (PhysicalHand == null)
            {
                PhysicalHand = _physicalHand as IHand;
            }
        }

        protected virtual void Start()
        {
            this.BeginStart(ref _started);
            this.AssertField(PhysicalHand, nameof(_physicalHand));
            this.AssertField(_renderer, nameof(_renderer));
            this.AssertField(_kinematicMaterial, nameof(_kinematicMaterial));
            this.AssertField(_physicalMaterial, nameof(_physicalMaterial));
            this.EndStart(ref _started);
        }

        protected virtual void OnEnable()
        {
            if (_started)
            {
                PhysicalHand.WhenHandUpdated += HandleHandUpdated;
                HandleHandUpdated();
            }
        }

        protected virtual void OnDisable()
        {
            if (_started)
            {
                PhysicalHand.WhenHandUpdated -= HandleHandUpdated;
            }
        }

        private void HandleHandUpdated()
        {
            Material material = IsPresentingPhysicalHand ? _physicalMaterial : _kinematicMaterial;
            if (_renderer.sharedMaterial != material)
            {
                _renderer.sharedMaterial = material;
            }
        }

        #region Inject

        public void InjectAllHandVisualMaterialSwapper(IHand physicalHand,
            Renderer renderer, Material kinematicMaterial, Material physicalMaterial)
        {
            InjectPhysicalHand(physicalHand);
            InjectRenderer(renderer);
            InjectKinematicMaterial(kinematicMaterial);
            InjectPhysicalMaterial(physicalMaterial);
        }

        public void InjectPhysicalHand(IHand physicalHand)
        {
            _physicalHand = physicalHand as UnityEngine.Object;
            PhysicalHand = physicalHand;
        }

        public void InjectRenderer(Renderer renderer)
        {
            _renderer = renderer;
        }

        public void InjectKinematicMaterial(Material kinematicMaterial)
        {
            _kinematicMaterial = kinematicMaterial;
        }

        public void InjectPhysicalMaterial(Material physicalMaterial)
        {
            _physicalMaterial = physicalMaterial;
        }

        #endregion Inject
    }
}
