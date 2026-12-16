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


using Oculus.Interaction.Input;
using System;

namespace Meta.XR.Interaction.Grab
{
    /// <summary>
    /// Represents the grab strength result from finger detection, combining
    /// an overall grab strength value with flags indicating which fingers
    /// are actively grabbing.
    /// </summary>
    public struct FingerGrabStrengthResult : IComparable<FingerGrabStrengthResult>
    {
        private float _grabStrength;
        private HandFingerFlags _grabbingFingers;

        /// <summary>
        /// The overall grab strength (0 = no grab, 1 = full grab).
        /// </summary>
        public float GrabStrength => _grabStrength;

        /// <summary>
        /// Flags indicating which fingers are actively participating in the grab.
        /// </summary>
        public HandFingerFlags GrabbingFingers => _grabbingFingers;

        public FingerGrabStrengthResult(float grabStrength, HandFingerFlags grabbingFingers)
        {
            _grabStrength = grabStrength;
            _grabbingFingers = grabbingFingers;
        }

        public int CompareTo(FingerGrabStrengthResult other)
        {
            //inverted since 1 (full grab strength) is better score than 0 (no grab strength)
            return other._grabStrength.CompareTo(this._grabStrength);
        }
    }
}
