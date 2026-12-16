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
using System.Reflection;
using Meta.XR.Interaction.Input;
using Meta.XR.Interaction.OpenXR;
using Oculus.Interaction.Editor;
using UnityEditor;
using UnityEngine;

namespace Meta.XR.Interaction.Editor
{
    /// <summary>
    /// Registers auto-wiring rules for Physical Interactions components, so their references are
    /// filled in when the component is added in the editor.
    /// </summary>
    [InitializeOnLoad]
    public static class PhysicalInteractionsAutoWiring
    {
        private static readonly FieldWiringStrategy[] TrackingSpaceStrategies =
        {
            WireFieldToTrackingSpace
        };

        static PhysicalInteractionsAutoWiring()
        {
            AutoWiring.Register(typeof(FromUnityXRHandSource), new[]
            {
                new ComponentWiringStrategyConfig("_trackingSpace", TrackingSpaceStrategies)
            });
            AutoWiring.Register(typeof(ControllerAnimatedHand), new[]
            {
                new ComponentWiringStrategyConfig("_trackingSpace", TrackingSpaceStrategies)
            });
        }

        /// <summary>
        /// Wires a <see cref="Transform"/> field to the tracking space found by
        /// <see cref="TrackingSpaceUtils.FindTrackingSpace"/>.
        /// </summary>
        public static bool WireFieldToTrackingSpace(MonoBehaviour monoBehaviour, FieldInfo field,
            Type targetType)
        {
            if (!targetType.IsAssignableFrom(typeof(Transform)))
            {
                return false;
            }

            Transform trackingSpace = TrackingSpaceUtils.FindTrackingSpace(monoBehaviour);
            if (trackingSpace == null)
            {
                return false;
            }

            field.SetValue(monoBehaviour, trackingSpace);
            EditorUtility.SetDirty(monoBehaviour);
            return true;
        }
    }
}
