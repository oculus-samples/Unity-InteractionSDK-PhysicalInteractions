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

using Oculus.Interaction;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Serialization;

namespace Meta.XR.Interaction.PhysicalInteractions
{
    /// <summary>
    /// A physics-based button that detects press and release actions through ArticulationBody joint position.
    /// </summary>
    /// <remarks>
    /// <para>
    /// ArticulationButton enables realistic button interactions driven by Unity's physics simulation.
    /// Unlike traditional button components that rely on triggers or collision detection, this uses the ArticulationBody's
    /// joint position to detect press/release states, resulting in more accurate and stable button behavior.
    /// </para>
    /// <para>
    /// Use ArticulationButton when:
    /// - You need physically realistic button mechanics (springs, damping, friction)
    /// - Buttons should resist being pressed based on drive settings
    /// - You want haptic feedback from physics-based resistance
    /// - Complex button mechanisms (levers, rotary dials, sliding switches)
    /// </para>
    /// <para>
    /// <b>Setup Requirements:</b><br/>
    /// The GameObject must have an ArticulationBody with at least one degree of freedom (prismatic or revolute joint).
    /// Configure the joint's drive settings to control button stiffness and return behavior.
    /// </para>
    /// <para>
    /// <b>Hysteresis:</b><br/>
    /// PressThreshold and ReleaseThreshold can be set to different values to create hysteresis, preventing rapid
    /// press/release flickering when the joint position hovers near the threshold. This is especially important for
    /// buttons with soft springs or when hands shake slightly during interaction.
    /// </para>
    /// <para>
    /// <b>Common Issues:</b><br/>
    /// - "dofCount == 0" error: Ensure the ArticulationBody has a joint type with at least one degree of freedom
    /// - Button not responding: Check that drive settings allow movement and that thresholds match your joint limits
    /// - Flickering: Increase the difference between PressThreshold and ReleaseThreshold
    /// </para>
    /// </remarks>
    /// <example>
    /// <code>
    /// // Example: Linear push button with spring return
    /// ArticulationButton button = gameObject.AddComponent&lt;ArticulationButton&gt;();
    /// button.InjectAllArticulationButton(
    ///     pressThreshold: 0.02f,
    ///     releaseThreshold: 0.01f,
    ///     pressIfGreaterThanThreshold: true,
    ///     cooldown: 0.2f,
    ///     debugLog: false);
    /// button.Pressed.AddListener(() => Debug.Log("Button pressed!"));
    /// button.Released.AddListener(() => Debug.Log("Button released!"));
    ///
    /// // ArticulationBody should be configured with:
    /// // - jointType = ArticulationJointType.PrismaticJoint
    /// // - xDrive with stiffness/damping for spring behavior
    /// </code>
    /// </example>
    public class ArticulationButton : MonoBehaviour
    {
        [Header("Articulation Body")]
        [SerializeField]
        [Optional(OptionalAttribute.Flag.DontHide)]
        [Tooltip("ArticulationBody with at least one degree of freedom")]
        private ArticulationBody _body = null;

        [Header("Press Detection")]
        [SerializeField]
        [Tooltip("Joint position threshold to trigger press (meters for prismatic, degrees for revolute)")]
        private float _pressThreshold = 0.02f;

        [SerializeField]
        [Tooltip("Joint position threshold to trigger release - set different from PressThreshold for hysteresis")]
        private float _releaseThreshold = 0.01f;

        [SerializeField]
        [Tooltip("If true, press when position >= threshold (extension); if false, press when position <= threshold (compression)")]
        private bool _pressIfGreaterThanThreshold = false;

        [SerializeField]
        [Tooltip("Minimum time in seconds between state changes to prevent rapid retriggering")]
        [Min(0f)]
        private float _cooldown = 0.2f;

        [Header("Events")]
        [SerializeField]
        [Optional(OptionalAttribute.Flag.DontHide)]
        [Tooltip("Invoked when button transitions to pressed state")]
        private UnityEvent _pressed = new UnityEvent();

        [SerializeField]
        [Optional(OptionalAttribute.Flag.DontHide)]
        [Tooltip("Invoked when button transitions to released state")]
        private UnityEvent _released = new UnityEvent();

        [Header("Debug")]
        [SerializeField]
        [Tooltip("Log button state changes and joint position (disable for performance)")]
        private bool _debugLog = false;

        protected bool _started;
        private float _cooldownRemaining;
        private bool _isPressed;
        private bool _hasLoggedNullBodyError;
        private bool _hasLoggedZeroDofError;

        /// <summary>
        /// The ArticulationBody monitored for button state. If unassigned, the button
        /// looks for one on its GameObject at startup. The body needs at least one degree of freedom.
        /// </summary>
        public ArticulationBody Body
        {
            get => _body;
            set => _body = value;
        }

        /// <summary>
        /// The joint position threshold that triggers a press, in meters for prismatic
        /// joints and degrees for rotational joints.
        /// </summary>
        public float PressThreshold
        {
            get => _pressThreshold;
            set => _pressThreshold = value;
        }

        /// <summary>
        /// The joint position threshold that triggers a release, in the same units as
        /// <see cref="PressThreshold"/>. Set the thresholds apart to create hysteresis.
        /// </summary>
        public float ReleaseThreshold
        {
            get => _releaseThreshold;
            set => _releaseThreshold = value;
        }

        /// <summary>
        /// Whether the joint presses at or above the press threshold. When false, it
        /// presses at or below the threshold.
        /// </summary>
        public bool PressIfGreaterThanThreshold
        {
            get => _pressIfGreaterThanThreshold;
            set => _pressIfGreaterThanThreshold = value;
        }

        /// <summary>
        /// Minimum time in seconds between state changes.
        /// </summary>
        public float Cooldown
        {
            get => _cooldown;
            set => _cooldown = value;
        }

        /// <summary>
        /// Event invoked when the button transitions from released to pressed.
        /// </summary>
        public UnityEvent Pressed
        {
            get => _pressed;
            set => _pressed = value;
        }

        /// <summary>
        /// Event invoked when the button transitions from pressed to released.
        /// </summary>
        public UnityEvent Released
        {
            get => _released;
            set => _released = value;
        }

        /// <summary>
        /// Whether to log button state changes and joint position.
        /// </summary>
        public bool DebugLog
        {
            get => _debugLog;
            set => _debugLog = value;
        }

        /// <summary>
        /// Indicates whether the button is currently pressed.
        /// </summary>
        public bool IsPressed => _isPressed;

        protected virtual void Reset()
        {
            if (_body == null)
            {
                _body = GetComponent<ArticulationBody>();
            }
        }

        protected virtual void Awake()
        {
            if (_body == null)
            {
                _body = GetComponent<ArticulationBody>();
            }
        }

        protected virtual void Start()
        {
            this.BeginStart(ref _started);
            this.AssertField(_body, nameof(_body));
            this.EndStart(ref _started);
        }

        protected virtual void OnEnable()
        {
            if (_started)
            {
                _cooldownRemaining = _cooldown * 2f;
            }
        }

        protected virtual void FixedUpdate()
        {
            if (_body == null)
            {
                if (_hasLoggedNullBodyError == false)
                {
                    Debug.LogError($"ArticulationBody is not assigned on {name}", this);
                    _hasLoggedNullBodyError = true;
                }

                return;
            }

            if (_body.dofCount == 0)
            {
                if (_hasLoggedZeroDofError == false)
                {
                    Debug.LogError($"ArticulationBody on {name} has no degrees of freedom! Cannot read button state.", this);
                    _hasLoggedZeroDofError = true;
                }

                return;
            }

            float jointPosition = _body.jointPosition[0];
            if (_body.jointType == ArticulationJointType.RevoluteJoint ||
                _body.jointType == ArticulationJointType.SphericalJoint)
            {
                // Unity reports rotational positions in radians and drive limits in degrees.
                jointPosition *= Mathf.Rad2Deg;
            }

            if (_debugLog)
            {
                Debug.Log($"{nameof(ArticulationButton)} jointPosition={jointPosition}");
            }

            if (_cooldownRemaining > 0f)
            {
                _cooldownRemaining -= Time.fixedDeltaTime;
                return;
            }

            if (_isPressed == false && (_pressIfGreaterThanThreshold
                ? jointPosition >= _pressThreshold
                : jointPosition <= _pressThreshold))
            {
                _isPressed = true;
                _cooldownRemaining = _cooldown;
                if (_debugLog)
                {
                    Debug.Log($"{nameof(ArticulationButton)} PRESSED!");
                }

                OnPressed();
            }
            else if (_isPressed && (_pressIfGreaterThanThreshold
                ? jointPosition <= _releaseThreshold
                : jointPosition >= _releaseThreshold))
            {
                _isPressed = false;
                _cooldownRemaining = _cooldown;
                if (_debugLog)
                {
                    Debug.Log($"{nameof(ArticulationButton)} RELEASED!");
                }

                OnReleased();
            }
        }

        /// <summary>
        /// Called when the button transitions to pressed state.
        /// </summary>
        /// <remarks>
        /// Override in derived classes to extend press behavior. Call base.OnPressed() to maintain event invocation.
        /// </remarks>
        protected virtual void OnPressed()
        {
            _pressed?.Invoke();
        }

        /// <summary>
        /// Called when the button transitions to released state.
        /// </summary>
        /// <remarks>
        /// Override in derived classes to extend release behavior. Call base.OnReleased() to maintain event invocation.
        /// </remarks>
        protected virtual void OnReleased()
        {
            _released?.Invoke();
        }

        #region Inject

        public void InjectOptionalBody(ArticulationBody body)
        {
            Body = body;
        }

        #endregion
    }
}
