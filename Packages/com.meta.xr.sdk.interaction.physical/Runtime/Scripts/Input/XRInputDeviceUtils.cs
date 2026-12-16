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
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;

namespace Meta.XR.Interaction.Input
{
    /// <summary>
    /// Classifies XR Input System devices independently of their tracking state.
    /// </summary>
    public static class XRInputDeviceUtils
    {
        private static readonly Dictionary<int, bool> _deviceIsHand = new Dictionary<int, bool>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCache()
        {
            _deviceIsHand.Clear();
        }

        /// <summary>
        /// Whether the device has the HandTracking characteristic. Classification is cached
        /// by device ID; empty capabilities remain uncached until the description is populated.
        /// </summary>
        public static bool IsHandDevice(InputDevice device)
        {
            if (_deviceIsHand.TryGetValue(device.deviceId, out bool cached))
            {
                return cached;
            }

            var capabilities = device.description.capabilities;
            if (string.IsNullOrEmpty(capabilities))
            {
                return false;
            }

            bool isHand = false;
            try
            {
                var descriptor = XRDeviceDescriptor.FromJson(capabilities);
                isHand = descriptor != null
                    && descriptor.characteristics.HasFlag(UnityEngine.XR.InputDeviceCharacteristics.HandTracking);
            }
            catch (Exception)
            {
                // Capabilities that aren't an XRDeviceDescriptor payload belong to a device
                // that isn't an XR hand.
            }

            _deviceIsHand[device.deviceId] = isHand;
            return isHand;
        }
    }
}
