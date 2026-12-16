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

using UnityEngine;

namespace Meta.XR.Interaction
{
    /// <summary>
    /// An interactable found by an <see cref="ICandidateProvider"/>, with where it was found from
    /// and where it was hit, in world space.
    /// </summary>
    public class CandidateData
    {
        public Interactable Interactable { get; set; }
        public Pose OriginPoseWorld { get; set; }
        public Vector3 HitPointWorld { get; set; }
        public Vector3 HitNormalWorld { get; set; }

        public void CopyFrom(CandidateData candidate)
        {
            Interactable = candidate.Interactable;
            OriginPoseWorld = candidate.OriginPoseWorld;
            HitPointWorld = candidate.HitPointWorld;
            HitNormalWorld = candidate.HitNormalWorld;
        }
    }
}
