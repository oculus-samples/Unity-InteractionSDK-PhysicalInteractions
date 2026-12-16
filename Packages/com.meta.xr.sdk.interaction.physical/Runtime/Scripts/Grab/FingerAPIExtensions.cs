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

using Oculus.Interaction.GrabAPI;
using Oculus.Interaction.Input;
using UnityEngine;

namespace Meta.XR.Interaction.Grab
{
    internal interface IFingerGrabState
    {
        bool GetFingerIsGrabbing(HandFinger finger);
        bool GetFingerIsGrabbingChanged(HandFinger finger, bool targetGrabState);
        float GetFingerGrabScore(HandFinger finger);
    }

    internal static class FingerAPIExtensions
    {
        public static bool IsSelectFingersChanged(this IFingerGrabState fingerState,
            in GrabbingRule fingers)
        {
            bool selectsWithOptionals = fingers.SelectsWithOptionals;
            bool anyFingerBeganGrabbing = false;

            for (int i = 0; i < Constants.NUM_FINGERS; i++)
            {
                HandFinger finger = (HandFinger)i;
                if (fingers[finger] == FingerRequirement.Required)
                {
                    if (!fingerState.GetFingerIsGrabbing(finger))
                    {
                        return false;
                    }

                    if (fingerState.GetFingerIsGrabbingChanged(finger, true))
                    {
                        anyFingerBeganGrabbing = true;
                    }
                }
                else if (selectsWithOptionals &&
                    fingers[finger] == FingerRequirement.Optional &&
                    fingerState.GetFingerIsGrabbingChanged(finger, true))
                {
                    return true;
                }
            }

            return anyFingerBeganGrabbing;
        }

        public static bool IsUnselectFingersChanged(this IFingerGrabState fingerState,
            in GrabbingRule fingers)
        {
            bool isAnyFingerGrabbing = false;
            bool anyFingerStoppedGrabbing = false;
            bool selectsWithOptionals = fingers.SelectsWithOptionals;

            for (int i = 0; i < Constants.NUM_FINGERS; i++)
            {
                HandFinger finger = (HandFinger)i;
                if (fingers[finger] == FingerRequirement.Ignored)
                {
                    continue;
                }

                isAnyFingerGrabbing |= fingerState.GetFingerIsGrabbing(finger);
                if (fingers[finger] == FingerRequirement.Required)
                {
                    if (fingerState.GetFingerIsGrabbingChanged(finger, false))
                    {
                        anyFingerStoppedGrabbing = true;
                        if (fingers.UnselectMode == FingerUnselectMode.AnyReleased)
                        {
                            return true;
                        }
                    }
                }
                else if (fingers[finger] == FingerRequirement.Optional &&
                    fingerState.GetFingerIsGrabbingChanged(finger, false))
                {
                    anyFingerStoppedGrabbing = true;
                    if (fingers.UnselectMode == FingerUnselectMode.AnyReleased &&
                        selectsWithOptionals)
                    {
                        return true;
                    }
                }
            }

            return !isAnyFingerGrabbing && anyFingerStoppedGrabbing;
        }

        public static HandFingerFlags HandGrabbingFingers(this IFingerGrabState fingerState)
        {
            HandFingerFlags grabbingFingers = HandFingerFlags.None;

            for (int i = 0; i < Constants.NUM_FINGERS; i++)
            {
                if (fingerState.GetFingerIsGrabbing((HandFinger)i))
                {
                    grabbingFingers |= (HandFingerFlags)(1 << i);
                }
            }

            return grabbingFingers;
        }

        public static float GetGraspScore(this IFingerGrabState fingerState,
            in GrabbingRule fingers, bool includeGrabbing)
        {
            float requiredMin = 1f;
            float optionalMax = 0f;
            bool anyRequired = false;
            bool usesOptionals = fingers.SelectsWithOptionals;

            for (int i = 0; i < Constants.NUM_FINGERS; i++)
            {
                HandFinger finger = (HandFinger)i;
                if (!includeGrabbing && fingerState.GetFingerIsGrabbing(finger))
                {
                    continue;
                }

                if (fingers[finger] == FingerRequirement.Ignored)
                {
                    continue;
                }

                if (fingers[finger] == FingerRequirement.Optional)
                {
                    optionalMax = Mathf.Max(optionalMax, fingerState.GetFingerGrabScore(finger));
                }
                else if (fingers[finger] == FingerRequirement.Required)
                {
                    anyRequired = true;
                    requiredMin = Mathf.Min(requiredMin, fingerState.GetFingerGrabScore(finger));
                }
            }

            return usesOptionals ? optionalMax : anyRequired ? requiredMin : 0f;
        }
    }
}
