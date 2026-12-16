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
using Meta.XR.Interaction.Input;
using Oculus.Interaction.Editor;
using UnityEditor;
using UnityEngine;
using Handedness = Oculus.Interaction.Input.Handedness;
using HandJointId = Oculus.Interaction.Input.HandJointId;
using EditorWorldSpace = Meta.XR.Interaction.Editor.EditorWorldSpace;

namespace Meta.XR.Interaction.Grab.Editor
{
    /// <summary>
    /// Editor-only <see cref="IHand"/> with owned display data. A v2 ghost prefab carries
    /// <see cref="TransformsFromHand"/> to draw caller-written data without feeding it back.
    /// </summary>
    internal sealed class HandGrabPoseGhost : IHand, IDisposable
    {
        private const string LeftPrefabGuid = "d9dc541401cdb6344b6715bdf8b568a8";
        private const string RightPrefabGuid = "e35aee2590f9826488d91efb69fa1712";

        private GameObject _root;
        private TransformsFromHand _transforms;

        public HandData HandData { get; }
        public Transform TrackingSpace { get; private set; }
        public event Action WhenHandUpdated = delegate { };

        public HandGrabPoseGhost(Handedness handedness, Transform parent)
        {
            string guid = handedness == Handedness.Left ? LeftPrefabGuid : RightPrefabGuid;
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                AssetDatabase.GUIDToAssetPath(guid));

            _root = UnityEngine.Object.Instantiate(prefab, parent);
            _root.name = $"{nameof(HandGrabPoseGhost)} ({handedness})";
            foreach (Transform child in _root.GetComponentsInChildren<Transform>(true))
            {
                child.gameObject.hideFlags = HideFlags.HideAndDontSave;
            }

            _transforms = _root.GetComponentInChildren<TransformsFromHand>(true);
            HandData = new HandData(handedness);
            _transforms.InjectInputHand(this);
            _root.SetActive(false);
        }

        /// <summary>
        /// Publishes caller-written display data once in the supplied tracking space and scale.
        /// </summary>
        public void Refresh(Transform trackingSpace, float scale = 1f)
        {
            TrackingSpace = EditorWorldSpace.Resolve(trackingSpace);
            _root.transform.localScale = Vector3.one * scale;
            PublishDisplay();
        }

        private void PublishDisplay()
        {
            if (!this.HasSkeleton())
            {
                Hide();
                return;
            }
            _root.SetActive(true);
            WhenHandUpdated.Invoke();
            // A listener can dispose the ghost during notification.
            if (_root == null || _transforms == null)
            {
                return;
            }
            // Edit mode may not have started the visualizer yet.
            HandBonePoseWriter.Write(this, _transforms.JointTransforms, HandJointMask.All);
        }

        public void Hide()
        {
            if (_root != null)
            {
                _root.SetActive(false);
            }
            for (int i = (int)HandJointId.HandStart; i < (int)HandJointId.HandEnd; i++)
            {
                HandData.SetJoint((HandJointId)i, default);
            }
        }

        public void Dispose()
        {
            if (_root != null)
            {
                UnityEngine.Object.DestroyImmediate(_root);
            }
            _root = null;
            _transforms = null;
        }
    }
}
