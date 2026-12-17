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
using System.Collections.Generic;
using Meta.XR.Interaction.Input;
using UnityEngine;
using HandJoint = Meta.XR.Interaction.Input.HandJoint;
using HandJointId = Oculus.Interaction.Input.HandJointId;
using HandJointUtils = Oculus.Interaction.Input.HandJointUtils;
using IHand = Meta.XR.Interaction.Input.IHand;

namespace Meta.XR.Interaction.PhysicalInteractions
{
    /// <summary>
    /// The collider shape fitted to a bone.
    /// </summary>
    public enum HandBoneColliderType
    {
        /// <summary>A capsule, the natural fit for a bone segment and the cheapest of the three.</summary>
        Capsule,

        /// <summary>A box, for bones that are poorly approximated by a cylinder.</summary>
        Box,

        /// <summary>
        /// A convex mesh. Substantially more expensive than the others on mobile hardware, and the
        /// convex hull is rebuilt on every scale change.
        /// </summary>
        Mesh,
    }

    /// <summary>
    /// Shape, material and self-collision configuration for one bone's collider.
    /// </summary>
    [Serializable]
    public struct HandBoneColliderInfo
    {
        [Header("Shape")]
        [SerializeField]
        [Tooltip("The collider shape fitted to this bone.")]
        private HandBoneColliderType _type;

        [SerializeField]
        [Tooltip("Convex mesh used when Type is Mesh.")]
        private Mesh _mesh;

        [SerializeField]
        [Tooltip("Per-axis scale applied to the fitted collider size.")]
        private Vector3 _localScaleFactor;

        [Header("Collision")]
        [SerializeField]
        [Tooltip("Physics material controlling friction and bounciness.")]
        private PhysicsMaterial _material;

        [SerializeField]
        [Tooltip("Joints this bone should not collide with, to suppress self-collision.")]
        private HandJointMask _preventCollisionWith;

        public HandBoneColliderInfo(HandBoneColliderType type, Mesh mesh, Vector3 localScaleFactor,
            PhysicsMaterial material, HandJointMask preventCollisionWith)
        {
            _type = type;
            _mesh = mesh;
            _localScaleFactor = localScaleFactor;
            _material = material;
            _preventCollisionWith = preventCollisionWith;
        }

        /// <summary>The collider shape fitted to this bone.</summary>
        public HandBoneColliderType Type => _type;

        /// <summary>Convex mesh used when <see cref="Type"/> is Mesh.</summary>
        public Mesh Mesh => _mesh;

        /// <summary>Per-axis scale applied to the fitted collider size.</summary>
        public Vector3 LocalScaleFactor => _localScaleFactor;

        /// <summary>Physics material controlling friction and bounciness.</summary>
        public PhysicsMaterial Material => _material;

        /// <summary>Joints this bone should not collide with, to suppress self-collision.</summary>
        public HandJointMask PreventCollisionWith => _preventCollisionWith;
    }

    /// <summary>
    /// Gives the hand physical presence by fitting a collider to each bone and resizing it as the
    /// hand deforms.
    /// </summary>
    /// <remarks>
    /// A bone runs from a joint to its parent, so each collider is parented to the start joint and
    /// sized from the distance between the two, padded by the tracked joint radii. Poses are read
    /// in <see cref="JointSpace.ParentSpace"/>, which is what makes that distance a simple
    /// magnitude.
    /// </remarks>
    [DisallowMultipleComponent]
    public class HandBoneColliders :
        HandProcessor<HandBoneColliderInfo, Collider>
    {
        /// <summary>Unity's CapsuleCollider.direction value for the Z axis, which bones run along.</summary>
        private const int CapsuleDirectionZ = 2;

        /// <summary>
        /// Radius multiplier for bones capped at one end — metacarpals, which butt against the
        /// wrist, and tips, which terminate.
        /// </summary>
        private const float BoneLengthPaddingSingle = 1f;

        /// <summary>
        /// Radius multiplier for mid-finger bones, extended at both ends so coverage stays
        /// continuous across a joint.
        /// </summary>
        private const float BoneLengthPaddingDouble = 2f;

        /// <summary>Radius used when the runtime reports none for either end of a bone.</summary>
        private const float FallbackJointRadius = 0.01f;

        /// <summary>Dimension changes below this, in meters, are not worth a PhysX shape rebuild.</summary>
        private const float ColliderResizeThreshold = 0.0005f;

        /// <summary>Mesh collider scale changes below this, in meters, are not worth a convex hull rebuild.</summary>
        private const float MeshRescaleThreshold = 0.001f;

        /// <summary>Below this squared length a bone has no usable direction to orient along.</summary>
        private const float MinimumBoneSqrLength = 0.0001f;

        private const int MaxOverlapColliders = 128;

        [Header("Physics Configuration")]
        [SerializeField]
        [Tooltip("Layer assigned to every bone collider, for collision filtering.")]
        private Layer _boneLayer;

        private bool _collidersEnabled = true;
        private readonly Collider[] _overlapResults = new Collider[MaxOverlapColliders];
        private readonly Pose[] _queryPoses = new Pose[(int)HandJointId.HandEnd];
        private readonly Bounds[] _queryBounds = new Bounds[(int)HandJointId.HandEnd];
        private readonly Collider[] _penetrationQueries = new Collider[3];
        private GameObject _queryObject;

        protected override JointSpace RequiredJointSpace => JointSpace.ParentSpace;

        public bool CollidersEnabled
        {
            get => _collidersEnabled;
            set
            {
                if (_collidersEnabled == value)
                {
                    return;
                }

                _collidersEnabled = value;
                ApplyColliderState();
            }
        }

        /// <summary>
        /// Tests the fitted bone shapes at a proposed tracked pose without moving the physics bones.
        /// Missing poses, uninitialized shapes and a full query buffer do not establish clearance.
        /// </summary>
        public bool IsPoseClear(HandData parentSpaceHandData, in Matrix4x4 trackingToWorld,
            in Quaternion trackingRotation)
        {
            if (parentSpaceHandData == null ||
                parentSpaceHandData.JointSpace != JointSpace.ParentSpace || _jointState == null)
            {
                return false;
            }

            Bounds handBounds = default;
            bool foundCollider = false;
            for (int i = 0; i < _jointState.Length; i++)
            {
                HandJointId jointId = (HandJointId)i;
                HandJointId parentId = HandJointUtils.JointParentList[i];
                HandBoneColliderInfo? info = FindJointInfo(jointId);
                Collider collider = GetJointState(jointId);
                if (parentId == HandJointId.Invalid || !info.HasValue ||
                    JointTransforms.GetTransform(jointId) == null)
                {
                    if (collider != null)
                    {
                        return false;
                    }

                    continue;
                }

                if (collider == null ||
                    !TryGetBoneGeometry(parentSpaceHandData, jointId, parentId,
                        out Pose bonePose, out float radius, out float boneLength) ||
                    !parentSpaceHandData.TryGetJointPoseInTrackingSpace(parentId, out Pose parentPose))
                {
                    return false;
                }

                Fit(collider, info.Value, radius, boneLength);
                Pose worldParent = HandBonePoseWriter.ToWorldPose(
                    parentPose, trackingToWorld, trackingRotation);
                _queryPoses[i] = new Pose(worldParent.position + worldParent.rotation *
                    Vector3.Scale(collider.transform.parent.lossyScale, bonePose.position),
                    worldParent.rotation * bonePose.rotation);
                if (!TryGetWorldBounds(collider, _queryPoses[i], out _queryBounds[i]))
                {
                    return false;
                }

                if (foundCollider)
                {
                    handBounds.Encapsulate(_queryBounds[i]);
                }
                else
                {
                    handBounds = _queryBounds[i];
                    foundCollider = true;
                }
            }

            if (!foundCollider)
            {
                return false;
            }

            Physics.SyncTransforms();
            int count = Physics.OverlapBoxNonAlloc(handBounds.center, handBounds.extents,
                _overlapResults, Quaternion.identity, Physics.AllLayers, QueryTriggerInteraction.Ignore);
            try
            {
                if (count == _overlapResults.Length)
                {
                    return false;
                }

                for (int i = 0; i < _jointState.Length; i++)
                {
                    Collider bone = GetJointState((HandJointId)i);
                    if (bone == null)
                    {
                        continue;
                    }

                    Pose pose = _queryPoses[i];
                    for (int j = 0; j < count; j++)
                    {
                        Collider other = _overlapResults[j];
                        if (other == null || Array.IndexOf(_jointState, other) >= 0 ||
                            !_queryBounds[i].Intersects(other.bounds) || !CanCollide(bone, other))
                        {
                            continue;
                        }

                        if (Penetrates(bone, pose, other))
                        {
                            return false;
                        }
                    }
                }

                return true;
            }
            finally
            {
                Array.Clear(_overlapResults, 0, count);
            }
        }

        private bool Penetrates(Collider bone, in Pose pose, Collider other)
        {
            if (_queryObject == null)
            {
                _queryObject = new GameObject("Hand clearance query");
                _queryObject.hideFlags = HideFlags.HideAndDontSave;
            }

            Collider query;
            switch (bone)
            {
                case CapsuleCollider capsule:
                    CapsuleCollider capsuleQuery = GetPenetrationQuery<CapsuleCollider>(
                        (int)HandBoneColliderType.Capsule);
                    capsuleQuery.direction = capsule.direction;
                    capsuleQuery.center = capsule.center;
                    capsuleQuery.radius = capsule.radius;
                    capsuleQuery.height = capsule.height;
                    query = capsuleQuery;
                    break;
                case BoxCollider box:
                    BoxCollider boxQuery = GetPenetrationQuery<BoxCollider>(
                        (int)HandBoneColliderType.Box);
                    boxQuery.center = box.center;
                    boxQuery.size = box.size;
                    query = boxQuery;
                    break;
                case MeshCollider mesh:
                    MeshCollider meshQuery = GetPenetrationQuery<MeshCollider>(
                        (int)HandBoneColliderType.Mesh);
                    if (meshQuery.sharedMesh != mesh.sharedMesh)
                    {
                        meshQuery.sharedMesh = mesh.sharedMesh;
                    }

                    query = meshQuery;
                    break;
                default:
                    return true;
            }

            query.transform.localScale = bone.transform.lossyScale;
            query.transform.SetPositionAndRotation(pose.position, pose.rotation);
            // ComputePenetration requires an enabled shape, even for an explicitly supplied pose.
            query.enabled = true;
            try
            {
                return Physics.ComputePenetration(query, pose.position, pose.rotation,
                    other, other.transform.position, other.transform.rotation, out _,
                    out float distance) && distance > 0f;
            }
            finally
            {
                query.enabled = false;
            }
        }

        private TCollider GetPenetrationQuery<TCollider>(int index) where TCollider : Collider
        {
            if (_penetrationQueries[index] == null)
            {
                TCollider query = _queryObject.AddComponent<TCollider>();
                query.enabled = false;
                if (query is MeshCollider mesh)
                {
                    mesh.convex = true;
                }

                query.isTrigger = true;
                _penetrationQueries[index] = query;
            }

            return (TCollider)_penetrationQueries[index];
        }

        protected override void OnDisable()
        {
            if (_started)
            {
                if (_queryObject != null)
                {
                    if (Application.isPlaying)
                    {
                        Destroy(_queryObject);
                    }
                    else
                    {
                        DestroyImmediate(_queryObject);
                    }

                    _queryObject = null;
                    Array.Clear(_penetrationQueries, 0, _penetrationQueries.Length);
                }
            }

            base.OnDisable();
        }

        private static bool CanCollide(Collider bone, Collider other)
        {
            if (Physics.GetIgnoreCollision(bone, other))
            {
                return false;
            }

            bool boneOverride = TryGetLayerOverride(bone, other.gameObject.layer, out bool boneAllows);
            bool otherOverride = TryGetLayerOverride(other, bone.gameObject.layer, out bool otherAllows);
            if (boneOverride && otherOverride)
            {
                if (boneAllows == otherAllows)
                {
                    return boneAllows;
                }

                if (bone.layerOverridePriority == other.layerOverridePriority)
                {
                    return false;
                }

                return bone.layerOverridePriority > other.layerOverridePriority ? boneAllows : otherAllows;
            }

            if (boneOverride || otherOverride)
            {
                return boneOverride ? boneAllows : otherAllows;
            }

            return !Physics.GetIgnoreLayerCollision(bone.gameObject.layer, other.gameObject.layer);
        }

        private static bool TryGetLayerOverride(Collider collider, int layer, out bool allows)
        {
            int mask = 1 << layer;
            allows = (collider.excludeLayers.value & mask) == 0;
            return !allows || (collider.includeLayers.value & mask) != 0;
        }

        private static bool TryGetWorldBounds(Collider collider, in Pose pose, out Bounds bounds)
        {
            Vector3 scale = collider.transform.lossyScale;
            Vector3 absoluteScale = scale.Abs();
            Vector3 center;
            Vector3 extents;
            switch (collider)
            {
                case CapsuleCollider capsule:
                    center = capsule.center;
                    float radius = capsule.radius * Mathf.Max(absoluteScale.x, absoluteScale.y);
                    extents = new Vector3(radius, radius,
                        Mathf.Max(radius, capsule.height * absoluteScale.z * 0.5f));
                    break;
                case BoxCollider box:
                    center = box.center;
                    extents = Vector3.Scale(box.size * 0.5f, absoluteScale);
                    break;
                case MeshCollider mesh when mesh.convex && mesh.sharedMesh != null:
                    center = mesh.sharedMesh.bounds.center;
                    extents = Vector3.Scale(mesh.sharedMesh.bounds.extents, absoluteScale);
                    break;
                default:
                    bounds = default;
                    return false;
            }

            Vector3 worldExtents = (pose.rotation * new Vector3(extents.x, 0f, 0f)).Abs() +
                (pose.rotation * new Vector3(0f, extents.y, 0f)).Abs() +
                (pose.rotation * new Vector3(0f, 0f, extents.z)).Abs();
            bounds = new Bounds(pose.position + pose.rotation * Vector3.Scale(center, scale),
                worldExtents * 2f);
            return true;
        }

        private void ApplyColliderState()
        {
            if (_jointState == null || _jointInitialized == null)
            {
                return;
            }

            for (int i = 0; i < _jointState.Length; i++)
            {
                if (_jointInitialized[i] && _jointState[i] != null)
                {
                    _jointState[i].enabled = _collidersEnabled;
                }
            }
        }

        protected override void InitJoints()
        {
            base.InitJoints();
            PreventCollisions();
        }

        protected override Collider InitJoint(HandJointId endJointId, Transform jointTransform,
            HandBoneColliderInfo jointInfo)
        {
            HandJointId startJointId = HandJointUtils.JointParentList[(int)endJointId];
            if (startJointId == HandJointId.Invalid)
            {
                // The wrist is the hierarchy root, so there is no bone running into it to fit.
                return null;
            }

            // The base only guarantees the end joint is mapped. Without the start joint there is
            // nothing to parent to, and SetParent(null) would leave a live collider at the origin.
            Transform startTransform = JointTransforms.GetTransform(startJointId);
            if (startTransform == null)
            {
                return null;
            }

            GameObject colliderGO = new GameObject($"Bone {endJointId}");
            colliderGO.layer = _boneLayer;
            colliderGO.transform.SetParent(startTransform, false);

            Collider collider;
            switch (jointInfo.Type)
            {
                case HandBoneColliderType.Capsule:
                    CapsuleCollider capsule = colliderGO.AddComponent<CapsuleCollider>();
                    capsule.direction = CapsuleDirectionZ;
                    capsule.sharedMaterial = jointInfo.Material;
                    collider = capsule;
                    break;

                case HandBoneColliderType.Box:
                    BoxCollider box = colliderGO.AddComponent<BoxCollider>();
                    box.sharedMaterial = jointInfo.Material;
                    collider = box;
                    break;

                case HandBoneColliderType.Mesh:
                    MeshCollider mesh = colliderGO.AddComponent<MeshCollider>();
                    mesh.convex = true;
                    mesh.sharedMesh = jointInfo.Mesh;
                    mesh.sharedMaterial = jointInfo.Material;
                    collider = mesh;
                    break;

                default:
                    return null;
            }

            collider.enabled = _collidersEnabled;
            return collider;
        }

        /// <summary>
        /// The collider lives on a GameObject this component created, so it is destroyed with it.
        /// </summary>
        protected override void DisposeJoint(HandJointId endJointId, Collider collider)
        {
            if (collider != null)
            {
                Destroy(collider.gameObject);
            }
        }

        protected override Collider ProcessJoint(HandJointId endJointId, Transform jointTransform,
            HandBoneColliderInfo jointInfo, Collider collider)
        {
            if (collider == null)
            {
                return null;
            }

            HandJointId startJointId = HandJointUtils.JointParentList[(int)endJointId];
            if (startJointId == HandJointId.Invalid)
            {
                // The hierarchy root has no bone running into it. Guarded here as well as in
                // InitJoint because Invalid is -1, which the joint accessors index with directly.
                return collider;
            }

            if (!TryGetBoneGeometry(HandData, endJointId, startJointId,
                out Pose bonePose, out float radius, out float boneLength))
            {
                return collider;
            }

            collider.transform.SetLocalPositionAndRotation(bonePose.position, bonePose.rotation);
            Fit(collider, jointInfo, radius, boneLength);
            return collider;
        }

        private static bool TryGetBoneGeometry(HandData handData, HandJointId endJointId,
            HandJointId startJointId, out Pose bonePose, out float radius, out float boneLength)
        {
            bonePose = Pose.identity;
            radius = 0f;
            boneLength = 0f;
            ref readonly HandJoint startJoint = ref handData.GetJointAsReadonlyReference(startJointId);
            ref readonly HandJoint endJoint = ref handData.GetJointAsReadonlyReference(endJointId);
            if (!startJoint.HasPose || !endJoint.HasPose)
            {
                return false;
            }

            radius = ((startJoint.Radius ?? FallbackJointRadius) +
                (endJoint.Radius ?? startJoint.Radius ?? FallbackJointRadius)) * 0.5f;

            Vector3 localEnd = endJoint.Pose.Value.position;
            float padding = startJointId.IsMetacarpal() || HandJointUtils.IsFingerTip(endJointId)
                ? BoneLengthPaddingSingle
                : BoneLengthPaddingDouble;
            boneLength = localEnd.magnitude + radius * padding;

            Vector3 direction = localEnd.sqrMagnitude > MinimumBoneSqrLength ? localEnd.normalized : Vector3.forward;
            bonePose = new Pose(-direction * radius, Quaternion.LookRotation(direction));
            return true;
        }

        private static void Fit(Collider collider, in HandBoneColliderInfo jointInfo, float radius, float boneLength)
        {
            switch (jointInfo.Type)
            {
                case HandBoneColliderType.Capsule:
                    CapsuleCollider capsule = (CapsuleCollider)collider;
                    float height = boneLength * jointInfo.LocalScaleFactor.z;
                    float capsuleRadius = radius * jointInfo.LocalScaleFactor.x;
                    if (Mathf.Abs(capsule.height - height) > ColliderResizeThreshold ||
                        Mathf.Abs(capsule.radius - capsuleRadius) > ColliderResizeThreshold)
                    {
                        capsule.center = Vector3.forward * (boneLength * 0.5f);
                        capsule.height = height;
                        capsule.radius = capsuleRadius;
                    }
                    break;

                case HandBoneColliderType.Box:
                    BoxCollider box = (BoxCollider)collider;
                    Vector3 size = BoneExtents(jointInfo, radius, boneLength);
                    if (Vector3.Distance(size, box.size) > ColliderResizeThreshold)
                    {
                        box.center = Vector3.forward * (boneLength * 0.5f);
                        box.size = size;
                    }
                    break;

                case HandBoneColliderType.Mesh:
                    MeshCollider mesh = (MeshCollider)collider;
                    Vector3 scale = BoneExtents(jointInfo, radius, boneLength);
                    if (Vector3.Distance(scale, mesh.transform.localScale) > MeshRescaleThreshold)
                    {
                        mesh.transform.localScale = scale;
                    }
                    break;
            }
        }

        private static Vector3 BoneExtents(in HandBoneColliderInfo jointInfo, float radius, float boneLength) =>
            new Vector3(
                2f * radius * jointInfo.LocalScaleFactor.x,
                2f * radius * jointInfo.LocalScaleFactor.y,
                boneLength * jointInfo.LocalScaleFactor.z);

        /// <summary>
        /// Suppresses collision between the bone pairs each joint's mask nominates.
        /// </summary>
        private void PreventCollisions()
        {
            for (int i = (int)HandJointId.HandStart; i < (int)HandJointId.HandEnd; i++)
            {
                HandJointId jointId = (HandJointId)i;
                Collider collider = GetJointState(jointId);
                HandBoneColliderInfo? jointInfo = FindJointInfo(jointId);

                if (collider == null || !jointInfo.HasValue ||
                    jointInfo.Value.PreventCollisionWith == HandJointMask.None)
                {
                    continue;
                }

                for (int j = (int)HandJointId.HandStart; j < (int)HandJointId.HandEnd; j++)
                {
                    if (i == j || !jointInfo.Value.PreventCollisionWith.Has((HandJointId)j))
                    {
                        continue;
                    }

                    Collider other = GetJointState((HandJointId)j);
                    if (other != null)
                    {
                        Physics.IgnoreCollision(collider, other, true);
                    }
                }
            }
        }

        #region Inject

        public void InjectAllHandBoneColliders(IHand inputHand,
            IHandJointTransforms jointTransforms, List<JointFilter<HandBoneColliderInfo>> jointInfo,
            Layer boneLayer)
        {
            InjectAllHandProcessor(inputHand, jointTransforms, jointInfo);
            InjectBoneLayer(boneLayer);
        }

        public void InjectBoneLayer(Layer boneLayer)
        {
            _boneLayer = boneLayer;
        }

        #endregion
    }
}
