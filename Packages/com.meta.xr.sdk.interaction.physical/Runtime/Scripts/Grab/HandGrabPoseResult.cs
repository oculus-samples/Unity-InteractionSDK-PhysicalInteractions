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

using Meta.XR.Interaction.Input;
using Oculus.Interaction.Grab;
using System;
using UnityEngine;
using JointFreedom = Oculus.Interaction.Input.JointFreedom;

namespace Meta.XR.Interaction.Grab
{
    /// <summary>
    /// Stored hand grab pose evaluation without display-hand geometry.
    /// Hydration reads the provider's current authored shape without recalculating
    /// the stored pose or score. The evaluation tracking-space transform remains live.
    /// </summary>
    public struct HandGrabPoseResult : IComparable<HandGrabPoseResult>
    {
        private readonly FingerFreedomCollection _fingersFreedom;
        private IHandGrabPose _computer;
        private Transform _trackingSpace;

        /// <summary>Whether this buffer currently contains a successful result.</summary>
        public bool IsValid { get; private set; }

        /// <summary>The target grab-point pose relative to the evaluation tracking space.</summary>
        public Pose RelativePose { get; private set; }
        /// <summary>The distance-based score for this grab pose.</summary>
        public GrabPoseScore Score { get; private set; }

        internal IHandGrabPose Computer => _computer;
        internal Transform TrackingSpace => _trackingSpace;
        /// <summary>The authored slide strength associated with this result.</summary>
        public float SlideStrength { get; private set; }
        /// <summary>
        /// The result-owned, read-only finger metadata. Default results expose all Free.
        /// </summary>
        public FingerFreedomCollection FingersFreedom => _fingersFreedom;

        /// <summary>
        /// Creates an evaluation independently copying finger metadata.
        /// Null finger metadata locks all fingers; non-null arrays must contain at least five values.
        /// Entries beyond the first five are ignored.
        /// </summary>
        public HandGrabPoseResult(
            IHandGrabPose computer,
            Transform trackingSpace,
            in Pose relativePose, in GrabPoseScore score,
            float slideStrength = 0f, JointFreedom[] fingersFreedom = null)
            : this(computer, trackingSpace, relativePose, score,
                new FingerFreedomCollection(fingersFreedom), slideStrength)
        {
        }

        /// <summary>
        /// Creates an evaluation copying inline finger metadata by value.
        /// </summary>
        public HandGrabPoseResult(
            IHandGrabPose computer,
            Transform trackingSpace,
            in Pose relativePose, in GrabPoseScore score,
            in FingerFreedomCollection fingersFreedom, float slideStrength = 0f)
        {
            _computer = computer;
            _trackingSpace = trackingSpace;
            RelativePose = relativePose;
            Score = score;
            SlideStrength = slideStrength;

            IsValid = true;

            _fingersFreedom = fingersFreedom;
        }

        public HandGrabPoseResult(Transform trackingSpace,
            in Pose relativePose, in GrabPoseScore score)
        {
            _computer = null;
            _trackingSpace = trackingSpace;
            RelativePose = relativePose;
            Score = score;
            SlideStrength = 0f;

            _fingersFreedom = new FingerFreedomCollection(null);

            IsValid = true;
        }

        /// <summary>
        /// Returns the stored target grab-point pose in world space.
        /// </summary>
        public Pose GetTargetPose()
        {
            return GetTargetPose(RelativePose);
        }

        /// <summary>
        /// Returns the local grab-point pose in world space.
        /// </summary>
        public Pose GetTargetPose(in Pose relativePose)
        {
            if (!IsValid)
            {
                return Pose.identity;
            }

            return _trackingSpace != null
                ? _trackingSpace.TransformPose(relativePose)
                : relativePose;
        }

        /// <summary>
        /// Copies the current authored shape into distinct caller-owned data in the stored
        /// tracking space, where a stored null means world space, never configured-space fallback.
        /// Invalid results return false without invoking the provider. Failure leaves destination
        /// contents unusable for this result. This does not recalculate the evaluation, mutate
        /// source/authored data, or notify provider hand listeners.
        /// Valid results require an authored provider and non-null, distinct source/destination data.
        /// </summary>
        public bool TryCopyHandData(IHand source, HandData destination)
        {
            return IsValid && _computer.TryCopyHandData(source, destination, _trackingSpace);
        }

        /// <summary>
        /// Reevaluates the stored provider for the current hand and world-space grab origin.
        /// Success replaces this entire evaluation; failure preserves its stored contents.
        /// Does not hydrate display-hand geometry or modify previously copied results.
        /// </summary>
        /// <param name="id">The identifier of the requesting interactor.</param>
        /// <param name="hand">The current hand requesting the grab pose.</param>
        /// <param name="origin">The world-space grab origin to evaluate against.</param>
        /// <remarks>
        /// Passes the stored tracking space to the provider. A stored null follows the provider's
        /// configured-space fallback for evaluation, unlike copying hand data into world space.
        /// Group-selected results reevaluate their stored winner, not the group's other candidates.
        /// Requires a stored provider and non-null hand and hand data; default and pose-only results
        /// have no provider and cannot be recalculated.
        /// </remarks>
        /// <returns>True if the provider succeeds and this result is replaced; otherwise false.</returns>
        public bool TryRecalculate(ulong id, IHand hand, in Pose origin)
        {
            if (_computer.TryCalculateHandGrabPose(id, hand, origin,
                out HandGrabPoseResult result, _trackingSpace))
            {
                CopyFrom(result);
                return true;
            }
            return false;
        }

        /// <summary>
        /// Copies the evaluation, including finger metadata by value.
        /// </summary>
        public void CopyFrom(HandGrabPoseResult other)
        {
            this = other;
        }

        /// <summary>
        /// Orders valid results so that an authored provider ranks ahead
        /// of a pose-only result, then defers to <see cref="GrabPoseScore.CompareTo"/>.
        /// Valid results rank ahead of invalid results.
        /// </summary>
        public int CompareTo(HandGrabPoseResult other)
        {
            if (IsValid != other.IsValid)
            {
                return IsValid ? -1 : 1;
            }
            if (!IsValid)
            {
                return 0;
            }
            if ((_computer != null) != (other._computer != null))
            {
                return _computer != null ? -1 : 1;
            }

            return Score.CompareTo(other.Score);
        }

        /// <summary>Read-only freedom metadata for five fingers, stored inline by value.</summary>
        public readonly struct FingerFreedomCollection
        {
            private readonly JointFreedom _thumb;
            private readonly JointFreedom _index;
            private readonly JointFreedom _middle;
            private readonly JointFreedom _ring;
            private readonly JointFreedom _pinky;

            /// <summary>
            /// Copies the first five values, or locks all fingers when the array is null.
            /// </summary>
            /// <exception cref="IndexOutOfRangeException">A non-null array contains fewer than five values.</exception>
            public FingerFreedomCollection(JointFreedom[] fingersFreedom)
            {
                _thumb = fingersFreedom?[0] ?? JointFreedom.Locked;
                _index = fingersFreedom?[1] ?? JointFreedom.Locked;
                _middle = fingersFreedom?[2] ?? JointFreedom.Locked;
                _ring = fingersFreedom?[3] ?? JointFreedom.Locked;
                _pinky = fingersFreedom?[4] ?? JointFreedom.Locked;
            }

            /// <summary>Returns the freedom for the specified finger.</summary>
            /// <param name="index">Thumb (0), index (1), middle (2), ring (3), or pinky (4).</param>
            /// <exception cref="IndexOutOfRangeException">The index is outside the range 0 through 4.</exception>
            public JointFreedom this[int index] => index switch
            {
                0 => _thumb,
                1 => _index,
                2 => _middle,
                3 => _ring,
                4 => _pinky,
                _ => throw new IndexOutOfRangeException()
            };
        }
    }
}
