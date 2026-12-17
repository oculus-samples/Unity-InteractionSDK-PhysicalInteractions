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
using Oculus.Interaction.Surfaces;
using UnityEngine;

namespace Meta.XR.Interaction.Pointing
{
    /// <summary>
    /// Configures an <see cref="Interactable"/> for poke interaction with a <see cref="PokeInteractor"/>,
    /// defining the target surface and the distance thresholds that govern hovering, selection, and cancellation.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Interactable))]
    public class PokeSetup : MonoBehaviour,
        PokeInteractor.IInteractionSetup
    {
        [Tooltip("Represents the pokeable surface area of this interactable.")]
        [SerializeField, Interface(typeof(ISurfacePatch))]
        private UnityEngine.Object _surfacePatch;

        [Header("Targeting")]
        [Tooltip("(Meters, World) The distance required for a poke interactor to enter hovering, " +
         "measured along the normal to the surface.")]
        [SerializeField]
        private float _enterHoverNormal = 0.15f;

        [Tooltip("(Meters, World) The distance required for a poke interactor to enter hovering, " +
         "measured along the tangent plane to the surface.")]
        [SerializeField]
        private float _enterHoverTangent = 0f;

        [Tooltip("(Meters, World) The distance required for a poke interactor to exit hovering, " +
         "measured along the normal to the surface.")]
        [SerializeField]
        private float _exitHoverNormal = 0.2f;

        [Tooltip("(Meters, World) The distance required for a poke interactor to exit hovering, " +
         "measured along the tangent plane to the surface.")]
        [SerializeField]
        private float _exitHoverTangent = 0f;

        [Tooltip("(Meters, World) If greater than zero, the distance required for a selecting " +
         "poke interactor to cancel selection, measured along the negative normal to the surface.")]
        [SerializeField]
        private float _cancelSelectNormal = 0.3f;

        [Tooltip("(Meters, World) If greater than zero, the distance required for a selecting " +
         "poke interactor to cancel selection, measured along the tangent plane to the surface.")]
        [SerializeField]
        private float _cancelSelectTangent = 0.03f;

        [Tooltip("(Meters, World) When two interactables are within this normal distance " +
         "of each other, tangent distance is used as a tiebreaker.")]
        [SerializeField]
        private float _closeDistanceThreshold = 0.001f;

        [InspectorName("Surface Behavior")]
        [SerializeField]
        private PokeInteraction.Settings _surfaceSettings = new PokeInteraction.Settings();

        /// <summary>
        /// The <see cref="PokeInteraction.Settings"/> controlling surface interaction behavior such as
        /// position pinning, recoil assist, and velocity expansion.
        /// </summary>
        public PokeInteraction.Settings SurfaceSettings => _surfaceSettings;

        /// <summary>
        /// The <see cref="ISurfacePatch"/> which provides both the backing surface (generally infinite)
        /// and pokeable area (generally finite) of this interactable.
        /// </summary>
        public ISurfacePatch SurfacePatch => _surfacePatch as ISurfacePatch;

        /// <summary>
        /// The distance required for a <see cref="PokeInteractor"/> to enter hovering, measured along the
        /// normal to the surface (in meters).
        /// </summary>
        public float EnterHoverNormal => _enterHoverNormal;

        /// <summary>
        /// The distance required for a <see cref="PokeInteractor"/> to enter hovering, measured along the
        /// tangent plane to the surface (in meters).
        /// </summary>
        public float EnterHoverTangent => _enterHoverTangent;

        /// <summary>
        /// The distance required for a <see cref="PokeInteractor"/> to exit hovering, measured along the
        /// normal to the surface (in meters).
        /// </summary>
        public float ExitHoverNormal => _exitHoverNormal;

        /// <summary>
        /// The distance required for a <see cref="PokeInteractor"/> to exit hovering, measured along the
        /// tangent plane to the surface (in meters).
        /// </summary>
        public float ExitHoverTangent => _exitHoverTangent;

        /// <summary>
        /// If greater than zero, the distance required for a selecting <see cref="PokeInteractor"/> to
        /// cancel selection, measured along the negative normal to the surface (in meters).
        /// </summary>
        public float CancelSelectNormal => _cancelSelectNormal;

        /// <summary>
        /// If greater than zero, the distance required for a selecting <see cref="PokeInteractor"/> to
        /// cancel selection, measured along the tangent plane to the surface (in meters).
        /// </summary>
        public float CancelSelectTangent => _cancelSelectTangent;

        /// <summary>
        /// The threshold below which distances near this surface are treated as equal in depth for the
        /// purposes of ranking, in world-space meters. When two interactables are within this distance
        /// of each other along the normal, tangent distance is used as a tiebreaker.
        /// </summary>
        public float CloseDistanceThreshold => _closeDistanceThreshold;
    }
}
