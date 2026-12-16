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
using Oculus.Interaction.Telemetry;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Meta.XR.Interaction.Telemetry
{
    internal static class ISDKPhysicalInteractionsTelemetry
    {
        internal const string PackageName = "com.meta.xr.sdk.interaction.physical";
        internal const string PackagePresent = "ISDK_PHYSICAL_PACKAGE_PRESENT";

        internal static bool SendEvent(string eventName, bool isRuntime, params string[] metadata)
        {
            try
            {
                if (!isRuntime)
                {
                    ISDKEngineTelemetryNative.Init();
                }

                return ISDKEngineTelemetryNative.SendUnifiedEvent(
                    isEssential: true,
                    productType: "InteractionSdk",
                    eventName: eventName,
                    eventMetadataJson: ISDKTelemetryUtils.BuildMetadataJson(metadata),
                    projectGuid: Application.identifier ?? string.Empty,
                    isInternalBuild: ISDKEngineTelemetryNative.OptionalTelemetryBool_False,
                    isRuntime: isRuntime ? ISDKEngineTelemetryNative.TelemetryBool_True
                        : ISDKEngineTelemetryNative.TelemetryBool_False);
            }
            catch (DllNotFoundException)
            {
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"[ISDK Physical Interactions Telemetry] Failed to send {eventName}: {exception.Message}");
            }

            return false;
        }
    }
}
