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
using UnityEngine;

namespace Meta.XR.Interaction.PhysicalInteractions
{
    /// <summary>
    /// Fades in a ghost of the input hand as it separates from the presented physical hand.
    /// </summary>
    public class HandDivergenceMaterialController : MonoBehaviour
    {
        [SerializeField, Interface(typeof(IHand))]
        [Tooltip("The hand that drives the physics simulation and the ghost pose.")]
        private UnityEngine.Object _inputHand;

        [SerializeField, Interface(typeof(IHand))]
        [Tooltip("The hand that publishes a skeleton while physics owns presentation.")]
        private UnityEngine.Object _physicalHand;

        [SerializeField]
        [Tooltip("The joint map on the root of the ghost hand hierarchy.")]
        private HandJointTransforms _ghostJoints;

        [SerializeField]
        [Tooltip("The ghost hand renderer, using the OculusHand shader.")]
        private Renderer _ghostRenderer;

        [SerializeField]
        [Tooltip("The wrist distances in meters where the fade starts and reaches maximum opacity.")]
        private Vector2 _distanceRange = new Vector2(0.05f, 0.4f);

        [SerializeField, Range(0f, 1f)]
        [Tooltip("The ghost fill opacity at the end of the distance fade.")]
        private float _maxFillOpacity = 0.57f;

        [SerializeField, Range(0f, 1f)]
        [Tooltip("The ghost outline opacity at the end of the distance fade.")]
        private float _maxOutlineOpacity = 0.6f;

        private static readonly int ColorTopId = Shader.PropertyToID("_ColorTop");
        private static readonly int ColorBottomId = Shader.PropertyToID("_ColorBottom");
        private static readonly int OutlineColorId = Shader.PropertyToID("_OutlineColor");
        private static readonly int OpacityId = Shader.PropertyToID("_Opacity");
        private static readonly int OutlineOpacityId = Shader.PropertyToID("_OutlineOpacity");

        private IHand InputHand { get; set; }
        private IHand PhysicalHand { get; set; }
        private MaterialPropertyBlock _properties;
        private bool _started;

        private void Start()
        {
            this.BeginStart(ref _started);
            InputHand = _inputHand as IHand;
            PhysicalHand = _physicalHand as IHand;
            this.AssertField(InputHand, nameof(_inputHand));
            this.AssertField(PhysicalHand, nameof(_physicalHand));
            this.AssertField(_ghostJoints, nameof(_ghostJoints));
            this.AssertField(_ghostRenderer, nameof(_ghostRenderer));
            _properties = new MaterialPropertyBlock();
            this.EndStart(ref _started);
        }

        private void OnEnable()
        {
            if (_started)
            {
                PhysicalHand.WhenHandUpdated += UpdateGhost;
                UpdateGhost();
            }
        }

        private void OnDisable()
        {
            if (_started)
            {
                PhysicalHand.WhenHandUpdated -= UpdateGhost;
                _ghostJoints.gameObject.SetActive(false);
            }
        }

        private void UpdateGhost()
        {
            float fade = 0f;
            if (PhysicalHand.HandData != null && PhysicalHand.TrackingSpace != null &&
                InputHand.HandData != null && InputHand.TrackingSpace != null &&
                PhysicalHand.TryGetRootPose(out Pose physicalWrist) &&
                InputHand.TryGetRootPose(out Pose inputWrist))
            {
                float distance = Vector3.Distance(physicalWrist.position, inputWrist.position);
                fade = Mathf.InverseLerp(_distanceRange.x, _distanceRange.y, distance);
            }

            GameObject ghost = _ghostJoints.gameObject;
            if (fade <= 0f || (_maxFillOpacity <= 0f && _maxOutlineOpacity <= 0f))
            {
                ghost.SetActive(false);
                return;
            }

            _ghostRenderer.GetPropertyBlock(_properties);
            _properties.SetColor(ColorTopId, Color.white);
            _properties.SetColor(ColorBottomId, Color.white);
            _properties.SetColor(OutlineColorId, Color.white);
            _properties.SetFloat(OpacityId, _maxFillOpacity * fade);
            _properties.SetFloat(OutlineOpacityId, _maxOutlineOpacity * fade);
            _ghostRenderer.SetPropertyBlock(_properties);

            if (!ghost.activeSelf)
            {
                HandBonePoseWriter.Write(InputHand, _ghostJoints, HandJointMask.All);
                ghost.SetActive(true);
            }
        }
    }
}
