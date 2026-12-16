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
using Oculus.Interaction;
using Oculus.Interaction.Grab;
using Meta.XR.Interaction.Grab.GrabSurfaces;
using IGrabSurface = Oculus.Interaction.Grab.GrabSurfaces.IGrabSurface;
using System;
using UnityEngine;
using UnityEngine.Serialization;
using FingersMetadata = Oculus.Interaction.Input.FingersMetadata;
using Handedness = Oculus.Interaction.Input.Handedness;
using HandJoint = Meta.XR.Interaction.Input.HandJoint;
using HandJointId = Oculus.Interaction.Input.HandJointId;
using JointFreedom = Oculus.Interaction.Input.JointFreedom;

namespace Meta.XR.Interaction.Grab
{
    [Flags]
    public enum SupportedHandedness
    {
        None = 0,
        Left = 1 << 0,
        Right = 1 << 1,
        Both = Left | Right
    }

    /// <summary>
    /// Authored hand pose data for a grab, including optional finger freedom,
    /// surface, and slide strength information.
    /// </summary>
    /// <remarks>
    /// Data comes from an optional <see cref="ExternalHand"/> or the authored pose.
    /// This component publishes the primary placed pose through <see cref="IHand"/>.
    /// Evaluation reads only the wrist; consumers explicitly hydrate their own data,
    /// generating opposite-handed geometry only when requested.
    /// </remarks>
    public class HandGrabPose : MonoBehaviour, IHand, IHandGrabPose
    {
        [Header("Hand Source")]

        [Tooltip("Optional live hand supplying the finger shape. Its wrist is placed at this transform before " +
            "optional mirroring. When unset, uses the authored pose.")]
        [FormerlySerializedAs("_hand")]
        [SerializeField, Optional(OptionalAttribute.Flag.DontHide), Interface(typeof(IHand))]
        private UnityEngine.Object _externalHand;

        [Header("Coordinate System")]

        [Tooltip("The transform the hand data is expressed relative to.")]
        [SerializeField]
        private Transform _trackingSpace;

        [Tooltip("The authored hand pose, or the latest placed external pose.")]
        [SerializeField]
        private HandData _handData = new HandData();

        [Tooltip("The hands supported by this pose. The opposite hand uses the mirrored pose. " +
            "None uses this transform as a point anchor without an authored hand.")]
        [SerializeField]
        private SupportedHandedness _supportedHandedness = SupportedHandedness.None;

        [Header("Mirroring")]

        [Tooltip("Normal of the mirror plane through the Tracking Space origin, in Tracking Space coordinates. " +
                    "Also used when swapping handedness.")]
        [SerializeField]
        private Vector3 _mirrorPlaneNormal = Vector3.right;

        [Tooltip("Per-joint freedom of the fingers. Only used when the hand data has a skeleton.")]
        [SerializeField]
        private JointFreedom[] _fingersFreedom = FingersMetadata.DefaultFingersFreedom();

        [Header("Pose Scoring")]

        [Tooltip("Balances pose scoring between positional distance and rotational alignment.")]
        [SerializeField]
        private PoseMeasureParameters _scoringModifier = new PoseMeasureParameters(0.8f);

        [Header("Grab Surface")]

        [Tooltip("Optional surface along which the grab pose can be snapped.")]
        [SerializeField, Optional(OptionalAttribute.Flag.DontHide), Interface(typeof(IGrabSurface))]
        private UnityEngine.Object _surface;

        [Tooltip("How quickly the grab slides toward the surface pose, in inverse seconds. " +
            "0 disables sliding; higher values follow more quickly.")]
        [SerializeField, Min(0f)]
        [ConditionalHide(nameof(_surface), null, ConditionalHideAttribute.DisplayMode.HideIfTrue)]
        private float _slideStrength = 0f;

        [NonSerialized]
        protected bool _started = false;
        [NonSerialized]
        private IHand _externalHandInstance;
        [NonSerialized]
        private IGrabSurface _surfaceInstance;

        internal IHand ExternalHand
        {
            get => _externalHandInstance ??= _externalHand as IHand;
            private set => _externalHandInstance = value;
        }
        internal SupportedHandedness SupportedHands => _supportedHandedness;
        internal Vector3 MirrorPlaneNormal => _mirrorPlaneNormal;
        internal IGrabSurface Surface
        {
            get => _surfaceInstance ??= _surface as IGrabSurface;
            private set => _surfaceInstance = value;
        }
        private HandData AuthoredData => ExternalHand != null ? ExternalHand.HandData : _handData;

        public Transform TrackingSpace => _trackingSpace;
        public HandData HandData => _handData;
        public event Action WhenHandUpdated = delegate { };
        public JointFreedom[] FingersFreedom => _fingersFreedom;
        public PoseMeasureParameters ScoreModifier => _scoringModifier;
        public float SlideStrength => _slideStrength;

        public bool TryCalculateHandGrabPose(ulong identifier, IHand sourceHand, in Pose grabPoint,
            out HandGrabPoseResult result, Transform trackingSpace = null)
        {
            result = default;
            if (trackingSpace == null)
            {
                trackingSpace = _trackingSpace;
            }

            if (_supportedHandedness == SupportedHandedness.None)
            {
                Pose anchorWorld = transform.GetPose();
                Pose anchorRelative = trackingSpace != null
                    ? trackingSpace.InverseTransformPose(anchorWorld)
                    : anchorWorld;
                GrabPoseScore anchorScore = new GrabPoseScore(grabPoint, anchorWorld, Pose.identity, _scoringModifier);
                result = new HandGrabPoseResult(trackingSpace, anchorRelative, anchorScore);
                return true;
            }

            if (!TryGetAuthoredWrist(sourceHand.HandData.Handedness, out Pose rootLocal)
                || !sourceHand.TryGetRootPose(out Pose sourceRootWorld))
            {
                return false;
            }

            GrabPoseScore score;
            Pose targetRootWorld;
            Pose offset = PoseUtils.Delta(sourceRootWorld, grabPoint);

            if (Surface != null)
            {
                IWorldReferencePoseConsumer referenceConsumer = Surface as IWorldReferencePoseConsumer;
                // Convert in the authored frame; the surface retargets this reference into the evaluation frame.
                referenceConsumer?.SetWorldReferencePose(_trackingSpace != null
                    ? _trackingSpace.TransformPose(rootLocal) : rootLocal);
                score = Surface.CalculateBestPoseAtSurface(sourceRootWorld, offset, out targetRootWorld, _scoringModifier, trackingSpace);
                referenceConsumer?.SetWorldReferencePose(null);
            }
            else
            {
                targetRootWorld = trackingSpace != null
                    ? trackingSpace.TransformPose(rootLocal)
                    : rootLocal;
                score = new GrabPoseScore(sourceRootWorld, targetRootWorld, offset, _scoringModifier);
            }

            Pose targetPoseWorld = PoseUtils.Multiply(targetRootWorld, offset);
            Pose relativePose = trackingSpace != null
                ? trackingSpace.InverseTransformPose(targetPoseWorld)
                : targetPoseWorld;

            result = new HandGrabPoseResult(
                computer: this,
                trackingSpace: trackingSpace,
                relativePose: relativePose,
                score: score,
                slideStrength: _slideStrength,
                fingersFreedom: _fingersFreedom);
            return true;
        }

        internal bool TryGetAuthoredWrist(Handedness handedness, out Pose wrist)
        {
            wrist = Pose.identity;
            HandData data = AuthoredData;
            if (!SupportsHandedness(handedness) || !HasSkeleton(data))
            {
                return false;
            }

            wrist = ExternalHand != null
                ? (_trackingSpace != null ? _trackingSpace.InverseTransformPose(transform.GetPose()) : transform.GetPose())
                : data.GetJointAsReadonlyReference(HandJointId.HandWristRoot).Pose.Value;
            if (handedness != data.Handedness)
            {
                wrist = HandDataMirroring.MirrorWrist(wrist, _mirrorPlaneNormal);
            }
            return true;
        }


        /// <summary>
        /// Copies the current authored or external hand shape with the source's handedness,
        /// parent-space joints, and the authored wrist converted to the supplied tracking space.
        /// </summary>
        /// <param name="source">The hand whose handedness is requested; its geometry is not copied.</param>
        /// <param name="destination">Distinct caller-owned data to receive the hand shape.</param>
        /// <param name="trackingSpace">The output tracking space. A supplied <c>null</c> means
        /// world space, not the provider's configured tracking space.</param>
        /// <remarks>
        /// Opposite-handed geometry is mirrored in the provider's configured tracking space
        /// before converting the wrist. External geometry uses this component's wrist placement.
        /// Does not require an evaluation result, rescore grab surfaces, mutate source/authored
        /// data, or emit hand updates. Source, source data, and destination must be non-null;
        /// destination must not alias tracked or authored data.
        /// </remarks>
        /// <returns>True if copying succeeds; false for unsupported handedness or a missing
        /// authored/external wrist. Failure leaves destination unchanged.</returns>
        public bool TryCopyHandData(IHand source, HandData destination, Transform trackingSpace)
        {
            return TryCopyAuthoredHandData(source.HandData.Handedness, destination, trackingSpace);
        }

        internal bool TryCopyAuthoredHandData(Handedness handedness, HandData destination, Transform trackingSpace)
        {
            if (!TryGetAuthoredWrist(handedness, out Pose wrist))
            {
                return false;
            }
            destination.CopyFrom(AuthoredData);
            destination.SetJointSpace(JointSpace.ParentSpace);
            if (destination.Handedness != handedness)
            {
                HandDataMirroring.MirrorAcrossPlane(destination, destination, _mirrorPlaneNormal);
            }

            // The requested wrist already includes external placement and mirroring in the provider's tracking space.
            HandJoint joint = destination.GetJoint(HandJointId.HandWristRoot);
            Pose worldWrist = _trackingSpace != null ? _trackingSpace.TransformPose(wrist) : wrist;
            joint.SetPose(trackingSpace != null ? trackingSpace.InverseTransformPose(worldWrist) : worldWrist);
            if (joint.HasTwist && trackingSpace != _trackingSpace)
            {
                Quaternion from = _trackingSpace != null ? _trackingSpace.rotation : Quaternion.identity;
                Quaternion to = trackingSpace != null ? trackingSpace.rotation : Quaternion.identity;
                joint.SetTwist(Quaternion.Inverse(to) * from * joint.Twist.Value);
            }
            destination.SetJoint(HandJointId.HandWristRoot, joint);
            return true;
        }

        internal void NotifyHandUpdated()
        {
            RefreshHands();
            WhenHandUpdated();
        }

        // Compatibility publication is independent from scoring and lazy consumer hydration.
        internal void RefreshHands()
        {
            RefreshExternalHandData();
            if (_supportedHandedness != SupportedHandedness.None && !SupportsHandedness(_handData.Handedness))
            {
                HandDataMirroring.MirrorAcrossPlane(_handData, _handData, _mirrorPlaneNormal);
            }
        }

        private void RefreshExternalHandData()
        {
            if (ExternalHand == null)
            {
                return;
            }

            _handData.CopyFrom(ExternalHand.HandData);
            Pose trackingPose = _trackingSpace != null
                ? _trackingSpace.InverseTransformPose(transform.GetPose())
                : transform.GetPose();
            JointSpace jointSpace = _handData.JointSpace;
            _handData.SetJointSpace(JointSpace.ParentSpace);
            HandJoint wrist = _handData.GetJoint(HandJointId.HandWristRoot);
            wrist.SetPose(trackingPose);
            _handData.SetJoint(HandJointId.HandWristRoot, wrist);
            _handData.SetJointSpace(jointSpace);
        }

        private bool SupportsHandedness(Handedness handedness)
        {
            return (_supportedHandedness & (SupportedHandedness)(1 << (int)handedness)) != SupportedHandedness.None;
        }

        private static bool HasSkeleton(HandData data)
        {
            return data.GetJointAsReadonlyReference(HandJointId.HandWristRoot).HasPose;
        }

        #region Editor Events

        protected virtual void Reset()
        {
            _trackingSpace = this.GetComponentInParent<IRelativeToRef>()?.RelativeTo;
        }

        #endregion

        protected virtual void Awake()
        {
            if (ExternalHand == null)
            {
                ExternalHand = _externalHand as IHand;
            }
            if (Surface == null)
            {
                Surface = _surface as IGrabSurface;
            }
        }

        protected virtual void Start()
        {
            this.BeginStart(ref _started);
            this.EndStart(ref _started);
        }

        protected virtual void OnEnable()
        {
            if (_started)
            {
                if (ExternalHand != null)
                {
                    ExternalHand.WhenHandUpdated += NotifyHandUpdated;
                }
                NotifyHandUpdated();
            }
        }

        protected virtual void OnDisable()
        {
            if (_started)
            {
                if (ExternalHand != null)
                {
                    ExternalHand.WhenHandUpdated -= NotifyHandUpdated;
                }
            }
        }

        #region Inject

        public void InjectAllHandGrabPose(Transform trackingSpace, HandData handData)
        {
            InjectTrackingSpace(trackingSpace);
            InjectHandData(handData);
        }

        public void InjectTrackingSpace(Transform trackingSpace)
        {
            _trackingSpace = trackingSpace;
        }

        public void InjectHandData(HandData handData)
        {
            _handData = handData;
            if (!HasSkeleton(handData))
            {
                _supportedHandedness = SupportedHandedness.None;
            }
            else if (_supportedHandedness != SupportedHandedness.Both)
            {
                _supportedHandedness = (SupportedHandedness)(1 << (int)handData.Handedness);
            }
        }

        public void InjectOptionalExternalHand(IHand hand)
        {
            ExternalHand = hand;
            _externalHand = hand as UnityEngine.Object;
            if (hand != null && _supportedHandedness == SupportedHandedness.None)
            {
                _supportedHandedness = (SupportedHandedness)(1 << (int)hand.HandData.Handedness);
            }
        }

        public void InjectOptionalMirroring(bool supportBothHands, Vector3 planeNormal)
        {
            _supportedHandedness = supportBothHands
                ? SupportedHandedness.Both
                : (SupportedHandedness)(1 << (int)_handData.Handedness);
            _mirrorPlaneNormal = planeNormal;
        }

        public void InjectSupportedHandedness(SupportedHandedness supportedHandedness)
        {
            _supportedHandedness = supportedHandedness;
        }

        public void InjectOptionalSurface(IGrabSurface surface)
        {
            _surface = surface as UnityEngine.Object;
            Surface = surface;
        }

        public void InjectOptionalFingersFreedom(JointFreedom[] fingersFreedom)
        {
            _fingersFreedom = fingersFreedom;
        }

        public void InjectOptionalScoreModifier(PoseMeasureParameters scoringModifier)
        {
            _scoringModifier = scoringModifier;
        }

        public void InjectOptionalSlideStrength(float slideStrength)
        {
            _slideStrength = slideStrength;
        }

        #endregion
    }
}
