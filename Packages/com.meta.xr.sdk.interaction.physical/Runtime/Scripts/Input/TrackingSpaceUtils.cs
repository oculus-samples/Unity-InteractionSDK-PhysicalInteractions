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

using Unity.XR.CoreUtils;
using UnityEngine;
#if USE_LEGACY_INPUT_HELPERS
using UnityEditor.XR.LegacyInputHelpers;
#endif

namespace Meta.XR.Interaction.Input
{
    /// <summary>
    /// Locates the tracking space of the XR rig a component sits under. Shared by runtime
    /// fallbacks and editor auto-wiring so both resolve the same transform.
    /// </summary>
    public static class TrackingSpaceUtils
    {
        /// <summary>
        /// Returns the camera floor offset object of the nearest ancestor <see cref="XROrigin"/>,
        /// or failing that of the nearest ancestor legacy <c>CameraOffset</c>. If the rig has no
        /// offset object assigned, the rig's own transform is returned. Returns null when the
        /// component is not under either rig.
        /// </summary>
        public static Transform FindTrackingSpace(Component component)
        {
            if (component == null)
            {
                return null;
            }

            XROrigin origin = component.GetComponentInParent<XROrigin>(true);
            if (origin != null)
            {
                return origin.CameraFloorOffsetObject != null
                    ? origin.CameraFloorOffsetObject.transform
                    : origin.transform;
            }

#if USE_LEGACY_INPUT_HELPERS
            CameraOffset cameraOffset = component.GetComponentInParent<CameraOffset>(true);
            if (cameraOffset != null)
            {
                return cameraOffset.cameraFloorOffsetObject != null
                    ? cameraOffset.cameraFloorOffsetObject.transform
                    : cameraOffset.transform;
            }
#endif

            return null;
        }
    }
}
