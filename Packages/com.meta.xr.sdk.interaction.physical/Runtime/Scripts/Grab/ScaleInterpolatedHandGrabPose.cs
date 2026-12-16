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

using System.Collections.Generic;
using Meta.XR.Interaction.Input;
using Oculus.Interaction;
using Oculus.Interaction.Grab;
using UnityEngine;
using UnityEngine.Serialization;
using Handedness = Oculus.Interaction.Input.Handedness;
using HandJoint = Meta.XR.Interaction.Input.HandJoint;
using HandJointId = Oculus.Interaction.Input.HandJointId;
using HandSkeleton = Oculus.Interaction.Input.HandSkeleton;

namespace Meta.XR.Interaction.Grab
{
    /// <summary>
    /// A family of hand grab poses keyed by their transform scale relative to the authored tracking space.
    /// Keys under the evaluation tracking space use that space to remove their inherited scale.
    /// Endpoints store joints at a common reference size; transform scale defines each key.
    /// Evaluation blends only scores and target wrists, including grab surfaces.
    /// Hydration selects keys at the source's current size and writes authored geometry into consumer data.
    /// Register this provider, not its individual keys, in a HandGrabPoseGroup.
    /// </summary>
    public class ScaleInterpolatedHandGrabPose : MonoBehaviour, IHandGrabPose
    {
        [SerializeField, Tooltip("Default tracking space used to measure and evaluate hand-size keys.")]
        private Transform _trackingSpace;

        [SerializeField, FormerlySerializedAs("_poseReferences")]
        [Tooltip("Hand grab poses. Keys come from transform scale relative to the tracking space, not list order.")]
        private List<HandGrabPose> _handGrabPoses = new List<HandGrabPose>();

        private readonly HandData _lowerHandData = new HandData();
        private readonly HandData _upperHandData = new HandData();

        internal static readonly float ReferenceLength = CalculateReferenceLength();

        protected bool _started;

        public Transform TrackingSpace => _trackingSpace;
        public IReadOnlyList<HandGrabPose> Poses => _handGrabPoses;

        private readonly struct ScaleRange
        {
            public HandGrabPoseResult Lower { get; }
            public HandGrabPoseResult Upper { get; }
            public float Factor { get; }

            public ScaleRange(in HandGrabPoseResult lower, in HandGrabPoseResult upper, float factor)
            {
                Lower = lower;
                Upper = upper;
                Factor = factor;
            }
        }

        public bool TryCalculateHandGrabPose(ulong identifier, IHand sourceHand, in Pose grabPoint,
            out HandGrabPoseResult result, Transform trackingSpace = null)
        {
            result = default;
            if (trackingSpace == null)
            {
                trackingSpace = _trackingSpace;
            }
            if (!sourceHand.TryGetRootPose(out Pose sourceWrist)
                || !TryCalculateRelativeScale(trackingSpace, sourceHand, out float scale)
                || !TrySelectEndpoints(scale, identifier, sourceHand, grabPoint, trackingSpace, out ScaleRange range))
            {
                return false;
            }

            Pose offset = PoseUtils.Delta(sourceWrist, grabPoint);
            Pose inverseOffset = Pose.identity;
            PoseUtils.Inverse(offset, ref inverseOffset);
            Pose wrist = BlendTargetWrist(range, trackingSpace, inverseOffset);
            Pose worldWrist = trackingSpace != null ? trackingSpace.TransformPose(wrist) : wrist;
            Pose targetGrabPoint = PoseUtils.Multiply(worldWrist, offset);

            GrabPoseScore score = GrabPoseScore.Lerp(range.Lower.Score, range.Upper.Score, range.Factor);
            float slide = Mathf.LerpUnclamped(range.Lower.SlideStrength, range.Upper.SlideStrength, range.Factor);
            result = new HandGrabPoseResult(computer: this,
                trackingSpace: trackingSpace,
                relativePose: trackingSpace != null ? trackingSpace.InverseTransformPose(targetGrabPoint) : targetGrabPoint,
                score: score,
                fingersFreedom: range.Lower.FingersFreedom,
                slideStrength: slide);

            return true;
        }

        /// <summary>
        /// Selects keys for the source's current size and handedness, then copies their blended
        /// geometry as parent-space joints with the authored wrist in the supplied tracking space.
        /// </summary>
        /// <param name="source">The hand whose current wrist-to-Middle1 length and handedness
        /// determine the requested geometry.</param>
        /// <param name="destination">Distinct caller-owned data to receive the blended hand shape.</param>
        /// <param name="trackingSpace">The space used to measure source size and express the output
        /// wrist. A supplied <c>null</c> means world space, not configured-space fallback.</param>
        /// <remarks>
        /// Reads current key geometry without requiring an evaluation result. Interpolation clamps
        /// to the authored key range; non-wrist joint positions and radii use the requested scale.
        /// Does not rescore keys or grab surfaces, mutate source/authored data, or emit hand updates.
        /// Source, source data, and destination must be non-null; destination must not alias tracked
        /// or authored data.
        /// </remarks>
        /// <returns>True if copying succeeds; false for missing source size geometry, no compatible
        /// keys, or a missing selected endpoint wrist. Failure leaves destination unchanged.</returns>
        public bool TryCopyHandData(IHand source, HandData destination, Transform trackingSpace)
        {
            return TryCalculateRelativeScale(trackingSpace, source, out float scale)
                && TrySelectKeys(scale, source.HandData.Handedness, trackingSpace,
                    out HandGrabPose lower, out HandGrabPose upper, out float factor)
                && TryBlendHandData(scale, destination, lower, upper, factor, source.HandData.Handedness, trackingSpace);
        }

        /// <summary>
        /// Measures wrist-to-Middle1 length relative to the default skeleton in the supplied space.
        /// A null tracking space represents world space.
        /// </summary>
        internal static bool TryCalculateRelativeScale(Transform trackingSpace, IHand hand, out float scale)
        {
            scale = 0f;
            HandData data = hand.HandData;
            if (!data.TryGetJointPoseInTrackingSpace(HandJointId.HandWristRoot, out Pose wrist)
                || !data.TryGetJointPoseInTrackingSpace(HandJointId.HandMiddle1, out Pose middle))
            {
                return false;
            }

            Vector3 vector = middle.position - wrist.position;
            if (hand.TrackingSpace != null)
            {
                vector = hand.TrackingSpace.TransformVector(vector);
            }
            if (trackingSpace != null)
            {
                vector = trackingSpace.InverseTransformVector(vector);
            }
            scale = vector.magnitude / ReferenceLength;
            return true;
        }

        private bool TrySelectKeys(float scale, Handedness handedness, Transform trackingSpace,
            out HandGrabPose lower, out HandGrabPose upper, out float factor)
        {
            lower = upper = null;
            factor = 0f;
            float lowerScale = 0f;
            float upperScale = 0f;
            for (int i = 0; i < _handGrabPoses.Count; i++)
            {
                HandGrabPose pose = _handGrabPoses[i];
                if ((pose.SupportedHands & (SupportedHandedness)(1 << (int)handedness))
                    == SupportedHandedness.None)
                {
                    continue;
                }
                // Prefab references do not inherit the evaluation tracking space's scale.
                Transform keyTrackingSpace = trackingSpace != null && pose.transform.IsChildOf(trackingSpace)
                    ? trackingSpace : _trackingSpace;
                float keyTrackingSpaceScale = keyTrackingSpace != null ? keyTrackingSpace.lossyScale.x : 1f;
                float keyScale = Mathf.Abs(pose.transform.lossyScale.x) / keyTrackingSpaceScale;
                if (keyScale <= scale && (lower == null || lowerScale < keyScale))
                {
                    lower = pose;
                    lowerScale = keyScale;
                }
                if (scale <= keyScale && (upper == null || keyScale < upperScale))
                {
                    upper = pose;
                    upperScale = keyScale;
                }
            }

            if (lower == null && upper == null)
            {
                return false;
            }
            if (lower == null)
            {
                lower = upper;
                lowerScale = upperScale;
            }
            else if (upper == null)
            {
                upper = lower;
                upperScale = lowerScale;
            }
            factor = upperScale > lowerScale ? (scale - lowerScale) / (upperScale - lowerScale) : 0f;
            return true;
        }

        private bool TrySelectEndpoints(float scale, ulong identifier, IHand source, in Pose grabPoint,
            Transform trackingSpace, out ScaleRange range)
        {
            range = default;
            if (!TrySelectKeys(scale, source.HandData.Handedness, trackingSpace,
                out HandGrabPose lower, out HandGrabPose upper, out float factor)
                || !lower.TryCalculateHandGrabPose(identifier, source, grabPoint,
                    out HandGrabPoseResult lowerResult, trackingSpace))
            {
                return false;
            }
            HandGrabPoseResult upperResult = lowerResult;
            if (upper != lower && !upper.TryCalculateHandGrabPose(identifier, source, grabPoint,
                out upperResult, trackingSpace))
            {
                return false;
            }
            range = new ScaleRange(lowerResult, upperResult, factor);
            return true;
        }

        private static Pose BlendTargetWrist(in ScaleRange range, Transform trackingSpace, in Pose inverseOffset)
        {
            float factor = range.Factor;
            // Remove the grab-point offset before interpolation; rotating endpoints have different offsets.
            Pose wrist = PoseUtils.Multiply(
                (factor == 1f ? range.Upper : range.Lower).GetTargetPose(), inverseOffset);
            wrist = trackingSpace != null ? trackingSpace.InverseTransformPose(wrist) : wrist;
            wrist.rotation = wrist.rotation.normalized;
            if (factor != 0f && factor != 1f)
            {
                Pose upper = PoseUtils.Multiply(range.Upper.GetTargetPose(), inverseOffset);
                upper = trackingSpace != null ? trackingSpace.InverseTransformPose(upper) : upper;
                upper.rotation = upper.rotation.normalized;
                PoseUtils.Lerp(wrist, upper, factor, ref wrist);
                wrist.rotation = wrist.rotation.normalized;
            }
            return wrist;
        }

        /// <summary>
        /// Blends normalized authored geometry into caller-owned data. Editor callers may extrapolate
        /// the factor and request reference-size geometry by passing a requested scale of one.
        /// Authored wrist placement deliberately does not evaluate grab surfaces.
        /// </summary>
        internal bool TryBlendHandData(float requestedScale, HandData destination,
            HandGrabPose lower, HandGrabPose upper, float factor, Handedness handedness, Transform trackingSpace)
        {
            // Normalize owned endpoint copies before blending; failed copies leave the destination untouched.
            if (!lower.TryCopyAuthoredHandData(handedness, _lowerHandData, trackingSpace)
                || (upper != lower && !upper.TryCopyAuthoredHandData(handedness, _upperHandData, trackingSpace)))
            {
                return false;
            }
            HandData upperData = upper == lower ? _lowerHandData : _upperHandData;

            for (int i = (int)HandJointId.HandStart; i < (int)HandJointId.HandEnd; i++)
            {
                HandJointId id = (HandJointId)i;
                HandJoint lowerJoint = _lowerHandData.GetJoint(id);
                HandJoint upperJoint = upperData.GetJoint(id);
                HandJoint joint = factor == 0f ? lowerJoint : factor == 1f ? upperJoint
                    : HandJoint.LerpUnclamped(in lowerJoint, in upperJoint, factor);
                if (id == HandJointId.HandWristRoot)
                {
                    Pose wrist = (factor == 1f ? upperJoint : lowerJoint).Pose.Value;
                    wrist.rotation = wrist.rotation.normalized;
                    if (factor != 0f && factor != 1f)
                    {
                        Pose upperWrist = upperJoint.Pose.Value;
                        upperWrist.rotation = upperWrist.rotation.normalized;
                        PoseUtils.Lerp(wrist, upperWrist, factor, ref wrist);
                        wrist.rotation = wrist.rotation.normalized;
                    }
                    joint.SetPose(wrist);
                }
                else
                {
                    if (joint.HasPose)
                    {
                        Pose pose = joint.Pose.Value;
                        joint.SetPose(new Pose(pose.position * requestedScale, pose.rotation));
                    }
                    if (joint.HasRadius)
                    {
                        joint.Radius *= requestedScale;
                    }
                }
                destination.SetJoint(id, joint);
            }
            destination.Handedness = handedness;
            destination.JointSpace = JointSpace.ParentSpace;
            return true;
        }

        private static float CalculateReferenceLength()
        {
            HandSkeleton skeleton = HandSkeleton.DefaultLeftSkeleton;
            Pose wrist = skeleton[(int)HandJointId.HandWristRoot].pose;
            Pose middle = PoseUtils.Multiply(wrist, PoseUtils.Multiply(
                skeleton[(int)HandJointId.HandMiddle0].pose,
                skeleton[(int)HandJointId.HandMiddle1].pose));
            return Vector3.Distance(wrist.position, middle.position);
        }

        protected virtual void Reset()
        {
            _trackingSpace = this.GetComponentInParent<IRelativeToRef>()?.RelativeTo;
        }

        protected virtual void Start()
        {
            this.BeginStart(ref _started);
            this.AssertCollectionField(_handGrabPoses, nameof(_handGrabPoses));
            this.EndStart(ref _started);
        }

        public void InjectAllScaleInterpolatedHandGrabPose(Transform trackingSpace, List<HandGrabPose> poses)
        {
            InjectTrackingSpace(trackingSpace);
            InjectPoses(poses);
        }

        public void InjectTrackingSpace(Transform trackingSpace)
        {
            _trackingSpace = trackingSpace;
        }

        public void InjectPoses(List<HandGrabPose> poses)
        {
            _handGrabPoses = poses;
        }
    }
}
