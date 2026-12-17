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

namespace Meta.XR.Interaction.Grab
{
    /// <summary>Controls when the visual hand blends toward the grab pose.</summary>
    public enum HandGrabVisualAlignmentType
    {
        /// <summary>Do not apply a visual grab pose during hover or selection.</summary>
        None,

        /// <summary>Fully align the wrist and fingers as soon as hover begins, regardless of grab strength.</summary>
        AlignHandOnHover,

        /// <summary>Blend only the fingers with grab strength during hover. Align the wrist on selection.</summary>
        AlignFingersDuringHover,

        /// <summary>Blend the wrist and fingers with grab strength while hovering.</summary>
        AlignHandDuringHover,

        /// <summary>
        /// Align the wrist on selection. Blend the fingers with grab strength until the tracked wrist
        /// reaches the grab pose, then fully align them.
        /// </summary>
        AlignHandOnSelect,

        /// <summary>Align the wrist and fingers only once the tracked wrist reaches the grab pose during selection.</summary>
        AlignHandOnReach,
    }
}
