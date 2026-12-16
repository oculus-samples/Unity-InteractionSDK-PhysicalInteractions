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

namespace Meta.XR.Interaction.Input
{
    /// <summary>
    /// A <see cref="TrackingStateActiveState"/> that is only active while the tracking state comes
    /// from a controller.
    /// </summary>
    /// <remarks>
    /// OpenXR can surface a tracked hand through the same controller bindings, so a tracking
    /// state action bound to a controller path may be driven by a hand. The device driving the
    /// action is checked for the HandTracking characteristic, and a hand is never active.
    /// </remarks>
    public class ControllerActiveState : TrackingStateActiveState
    {
        public override bool Active
        {
            get
            {
                if (!base.Active)
                {
                    return false;
                }

                var control = TrackingStateAction.activeControl;
                return control != null && !XRInputDeviceUtils.IsHandDevice(control.device);
            }
        }
    }
}
