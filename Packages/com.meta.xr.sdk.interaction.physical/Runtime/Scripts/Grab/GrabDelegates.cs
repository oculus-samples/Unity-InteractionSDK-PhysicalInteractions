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

namespace Meta.XR.Interaction.Grab
{
    /// <summary>
    /// Returns a world-space <see cref="Pose"/> that represents a position and rotation.
    /// </summary>
    public delegate Pose GetPoseDelegate();

    /// <summary>
    /// Computes a per-candidate result and target pose for a grab
    /// <see cref="Interactable"/>. Returns <c>true</c> if the calculation succeeded.
    /// </summary>
    /// <typeparam name="TResult">The arbitrary result type produced for each candidate (no ordering required).</typeparam>
    /// <param name="candidate">The interactable to score.</param>
    /// <param name="result">When the method returns <c>true</c>, the computed per-candidate result.</param>
    /// <param name="pose">When the method returns <c>true</c>, the computed target pose for the candidate.</param>
    /// <returns><c>true</c> if a result and pose were produced; otherwise <c>false</c>.</returns>
    public delegate bool InteractableResultDelegate<TResult>(Interactable candidate, out TResult result, out Pose pose);

    /// <summary>
    /// Evaluates available candidates and outputs the best one.
    /// Returns <c>true</c> if a valid candidate was found.
    /// </summary>
    /// <param name="bestCandidate">When the method returns <c>true</c>, the best candidate found.</param>
    /// <returns><c>true</c> if a valid candidate was found; otherwise <c>false</c>.</returns>
    public delegate bool TryComputeCandidateDelegate(out Interactable bestCandidate);
}
