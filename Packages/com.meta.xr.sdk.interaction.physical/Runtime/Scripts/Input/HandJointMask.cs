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
using HandJointId = Oculus.Interaction.Input.HandJointId;

namespace Meta.XR.Interaction.Input
{
    /// <summary>
    /// A set of hand joints, selected as checkboxes in the Inspector.
    /// </summary>
    /// <remarks>
    /// Bit <i>N</i> is <see cref="HandJointId"/> <i>N</i>, so a mask can be tested against a joint
    /// id by shifting. This is an authoring type: it says which joints a piece of per-joint
    /// configuration applies to, and holds no hand data itself.
    /// </remarks>
    [Flags]
    public enum HandJointMask
    {
        None = 0,

        Palm = 1 << (int)HandJointId.HandPalm,
        Wrist = 1 << (int)HandJointId.HandWristRoot,

        Thumb1 = 1 << (int)HandJointId.HandThumb1,
        Thumb2 = 1 << (int)HandJointId.HandThumb2,
        Thumb3 = 1 << (int)HandJointId.HandThumb3,
        ThumbTip = 1 << (int)HandJointId.HandThumbTip,

        Index0 = 1 << (int)HandJointId.HandIndex0,
        Index1 = 1 << (int)HandJointId.HandIndex1,
        Index2 = 1 << (int)HandJointId.HandIndex2,
        Index3 = 1 << (int)HandJointId.HandIndex3,
        IndexTip = 1 << (int)HandJointId.HandIndexTip,

        Middle0 = 1 << (int)HandJointId.HandMiddle0,
        Middle1 = 1 << (int)HandJointId.HandMiddle1,
        Middle2 = 1 << (int)HandJointId.HandMiddle2,
        Middle3 = 1 << (int)HandJointId.HandMiddle3,
        MiddleTip = 1 << (int)HandJointId.HandMiddleTip,

        Ring0 = 1 << (int)HandJointId.HandRing0,
        Ring1 = 1 << (int)HandJointId.HandRing1,
        Ring2 = 1 << (int)HandJointId.HandRing2,
        Ring3 = 1 << (int)HandJointId.HandRing3,
        RingTip = 1 << (int)HandJointId.HandRingTip,

        Pinky0 = 1 << (int)HandJointId.HandPinky0,
        Pinky1 = 1 << (int)HandJointId.HandPinky1,
        Pinky2 = 1 << (int)HandJointId.HandPinky2,
        Pinky3 = 1 << (int)HandJointId.HandPinky3,
        PinkyTip = 1 << (int)HandJointId.HandPinkyTip,

        All = (1 << (int)HandJointId.HandEnd) - 1,
    }

    /// <summary>
    /// Extensions for <see cref="HandJointMask"/>.
    /// </summary>
    public static class HandJointMaskExtensions
    {
        /// <summary>
        /// Whether <paramref name="mask"/> selects <paramref name="jointId"/>.
        /// </summary>
        public static bool Has(this HandJointMask mask, HandJointId jointId)
        {
            // C# masks shift counts to the low five bits, so an unguarded 1 << Invalid (-1) would
            // silently test bit 31 rather than failing.
            if (jointId < HandJointId.HandStart || jointId >= HandJointId.HandEnd)
            {
                return false;
            }

            return ((int)mask & (1 << (int)jointId)) != 0;
        }
    }
}
