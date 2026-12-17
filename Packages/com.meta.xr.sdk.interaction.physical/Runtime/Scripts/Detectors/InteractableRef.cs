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
using UnityEngine;

namespace Meta.XR.Interaction.Detectors
{
    /// <summary>
    /// Links the colliders on this GameObject (and, if it has a Rigidbody, every collider attached
    /// to that Rigidbody) to an <see cref="Interactable"/>. While enabled, the link is registered
    /// with <see cref="InteractableDetectionUtils"/>, in edit mode as well as play mode.
    /// </summary>
    [ExecuteAlways]
    public sealed class InteractableRef : MonoBehaviour
    {
        [SerializeField]
        private Interactable _interactable;

        [NonSerialized]
        private Interactable _registeredInteractable;

        public Interactable GetInteractable() => _interactable;

        public void SetInteractable(Interactable interactable)
        {
            _interactable = interactable;
            UpdateRegistration();
        }

        private void OnEnable()
        {
            UpdateRegistration();
        }

        private void Start()
        {
            if (Application.isPlaying)
            {
                this.AssertField(_interactable, nameof(_interactable));
            }
        }

        private void OnDisable()
        {
            Unregister();
        }

        private void UpdateRegistration()
        {
            // Prefab assets are not in a valid scene and must not register.
            Interactable target = isActiveAndEnabled && gameObject.scene.IsValid()
                ? _interactable
                : null;
            if (ReferenceEquals(target, _registeredInteractable))
            {
                return;
            }

            Unregister();
            if (target != null)
            {
                InteractableDetectionUtils.Register(this, target);
                _registeredInteractable = target;
            }
        }

        private void Unregister()
        {
            if (!ReferenceEquals(_registeredInteractable, null))
            {
                InteractableDetectionUtils.Unregister(this, _registeredInteractable);
                _registeredInteractable = null;
            }
        }

#if UNITY_EDITOR
        // Inspector edits and undo write _interactable without going through SetInteractable.
        private void OnValidate()
        {
            UpdateRegistration();
        }

        private void Reset()
        {
            if (_interactable == null)
            {
                _interactable = GetComponentInChildren<Interactable>();
            }
            if (_interactable == null)
            {
                _interactable = GetComponentInParent<Interactable>();
            }
            UpdateRegistration();
        }
#endif
    }
}
