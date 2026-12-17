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
using Oculus.Interaction;
using Oculus.Interaction.Input;
using UnityEngine;

namespace Meta.XR.Interaction.Adapters
{
    /// <summary>
    /// Presents a V2 XR camera through the V1 HMD contract.
    /// </summary>
    public class V1HmdFromV2Camera : MonoBehaviour, IHmd
    {
        [SerializeField]
        [Tooltip("The V2 rig's head camera transform.")]
        private Transform _cameraTransform;

        protected bool _started = false;

        public event Action WhenUpdated = delegate { };

        protected virtual void Start()
        {
            this.BeginStart(ref _started);
            this.AssertField(_cameraTransform, nameof(_cameraTransform));
            this.EndStart(ref _started);
        }

        protected virtual void LateUpdate()
        {
            if (_started)
            {
                WhenUpdated();
            }
        }

        public bool TryGetRootPose(out Pose pose)
        {
            if (_cameraTransform == null)
            {
                pose = Pose.identity;
                return false;
            }

            pose = new Pose(_cameraTransform.position, _cameraTransform.rotation);
            return true;
        }

        #region Inject

        public void InjectAllV1HmdFromV2Camera(Transform cameraTransform)
        {
            InjectCameraTransform(cameraTransform);
        }

        public void InjectCameraTransform(Transform cameraTransform)
        {
            _cameraTransform = cameraTransform;
        }

        #endregion Inject
    }
}
