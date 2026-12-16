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
using UnityEngine;

namespace Meta.XR.Interaction.PhysicalInteractions
{
    /// <summary>
    /// Selects which of a PD controller's outputs log their intermediate terms.
    /// </summary>
    [Flags]
    public enum PDControllerDebugFlags
    {
        None = 0,
        LogForce = 1 << 0,
        LogTorque = 1 << 1,
        All = LogForce | LogTorque,
    }

    /// <summary>
    /// Flag tests for <see cref="PDControllerDebugFlags"/> that avoid the boxing
    /// <see cref="Enum.HasFlag"/> incurs, since these run per joint per physics step.
    /// </summary>
    public static class PDControllerDebugFlagsExtensions
    {
        public static bool HasFlagNoAlloc(this PDControllerDebugFlags value,
            PDControllerDebugFlags flag) => ((int)value & (int)flag) == (int)flag;
    }

    /// <summary>
    /// Spring (P) and damping (D) gains for one axis group.
    /// </summary>
    /// <remarks>
    /// P and D are not slopes. Each is a point on the response curve: X is the maximum input and Y
    /// the output at that input, so the slope is Y/X and the output is clamped at Y.
    /// </remarks>
    [Serializable]
    public struct PDParams
    {
        [Header("Stiffness and Damping")]
        [Tooltip("Proportional (spring) term. X: max deviation, Y: max force at that deviation")]
        public Vector2 P;

        [Tooltip("Derivative (damping) term. X: max velocity, Y: max damping force at that velocity")]
        public Vector2 D;

        [Header("Response Curves")]
        [Tooltip("Easing function for non-linear spring response")]
        public EasingFunction EasingP;

        [Tooltip("Easing function for non-linear damping response")]
        public EasingFunction EasingD;
    }

    /// <summary>
    /// Position and rotation gains for a full six-degree-of-freedom PD controller.
    /// </summary>
    [Serializable]
    public struct PDConfig
    {
        [Tooltip("PD parameters for position control (linear motion)")]
        public PDParams Position;

        [Tooltip("PD parameters for rotation control (angular motion)")]
        public PDParams Rotation;

        [Header("Debug Options")]
        [Tooltip("Logging level for debug output from this controller")]
        public PDControllerDebugFlags Log;
    }

    /// <summary>
    /// Proportional-derivative control for physics-driven motion: the P term pulls toward a target
    /// like a spring, the D term damps against velocity.
    /// </summary>
    /// <remarks>
    /// This is what makes a physics hand chase its tracked pose and stop when something blocks it,
    /// rather than teleporting through.
    /// </remarks>
    public static class PDController
    {
        /// <summary>
        /// Force, in Newtons, driving a body toward a target position and velocity. All arguments
        /// are world space.
        /// </summary>
        public static Vector3 ComputeForce(Vector3 targetValue, Vector3 currentValue,
            Vector3 targetVelocity, Vector3 currentVelocity, PDParams pdParams,
            PDControllerDebugFlags debug)
        {
            Vector3 error = targetValue - currentValue;                 // m
            Vector3 errorVelocity = targetVelocity - currentVelocity;   // m/s
            return Common(error, errorVelocity, pdParams, debug, false);
        }

        /// <summary>
        /// Torque, in Newton-metres as an axis-angle vector, driving a body toward a target
        /// rotation and angular velocity. All arguments are world space.
        /// </summary>
        public static Vector3 ComputeTorque(Quaternion targetValue, Quaternion currentValue,
            Vector3 targetVelocity, Vector3 currentVelocity, PDParams pdParams,
            PDControllerDebugFlags debug)
        {
            // A delta time of 1 turns the angular velocity into the plain rotation delta in radians.
            Vector3 errorPosition = currentValue.AngularVelocityTo(targetValue, 1f); // rad
            Vector3 errorVelocity = targetVelocity - currentVelocity;                // rad/s

            // The gains are authored in degrees, but the error is in radians. Only the input side
            // of each gain converts — P.y and D.y are torques and stay in N·m.
            pdParams.P.x *= Mathf.Deg2Rad;
            pdParams.D.x *= Mathf.Deg2Rad;
            return Common(errorPosition, errorVelocity, pdParams, debug, true);
        }

        /// <summary>
        /// Force and torque together, driving a body toward a target pose and twist in world space.
        /// </summary>
        public static Wrench ComputeWrench(Pose targetPose, Pose currentPose, Twist targetTwist,
            Twist currentTwist, PDConfig config)
        {
            Vector3 force = ComputeForce(
                targetPose.position,
                currentPose.position,
                targetTwist.velocity,
                currentTwist.velocity,
                config.Position,
                config.Log);

            Vector3 torque = ComputeTorque(
                targetPose.rotation,
                currentPose.rotation,
                targetTwist.angularVelocity,
                currentTwist.angularVelocity,
                config.Rotation,
                config.Log);

            return new Wrench(force, torque);
        }

        /// <summary>
        /// The shared P + D computation, with easing applied to each term and the result clamped.
        /// </summary>
        private static Vector3 Common(Vector3 error, Vector3 errorVelocity, PDParams pdParams,
            PDControllerDebugFlags debug, bool isTorque)
        {
            // Negative gains would invert the spring and push away from the target.
            pdParams.P = Vector2.Max(pdParams.P, Vector2.zero);
            pdParams.D = Vector2.Max(pdParams.D, Vector2.zero);

            // The gains are max-input/max-output points, so recover the slope as Y/X.
            float pSlope = pdParams.P.x > 0f ? pdParams.P.y / pdParams.P.x : 0f;
            float dSlope = pdParams.D.x > 0f ? pdParams.D.y / pdParams.D.x : 0f;

            Vector3 pFraction = pdParams.P.x > 0f
                ? error.Abs() * (1f / pdParams.P.x)
                : Vector3.one;
            pFraction = pFraction.Clamped(Vector3.zero, Vector3.one);

            Vector3 dFraction = pdParams.D.x > 0f
                ? errorVelocity.Abs() * (1f / pdParams.D.x)
                : Vector3.one;
            dFraction = dFraction.Clamped(Vector3.zero, Vector3.one);

            Vector3 pEasing = new Vector3(
                pdParams.EasingP.Evaluate(pFraction.x),
                pdParams.EasingP.Evaluate(pFraction.y),
                pdParams.EasingP.Evaluate(pFraction.z));
            Vector3 dEasing = new Vector3(
                pdParams.EasingD.Evaluate(dFraction.x),
                pdParams.EasingD.Evaluate(dFraction.y),
                pdParams.EasingD.Evaluate(dFraction.z));

            // Easing is expressed as a factor against the linear response, so an axis with no error
            // contributes nothing — SafeDivide returning 0 for a zero divisor is what guarantees it.
            Vector3 pEasingFactor = pEasing.SafeDivide(pFraction);
            Vector3 dEasingFactor = dEasing.SafeDivide(dFraction);

            Vector3 pTerm = pSlope * Vector3.Scale(error, pEasingFactor);
            Vector3 pClamped = Vector3.ClampMagnitude(pTerm, pdParams.P.y);

            Vector3 dTerm = dSlope * Vector3.Scale(errorVelocity, dEasingFactor);
            Vector3 dClamped = Vector3.ClampMagnitude(dTerm, pdParams.D.y);

            Vector3 total = pClamped + dClamped;

            bool logDebug =
                (!isTorque && debug.HasFlagNoAlloc(PDControllerDebugFlags.LogForce)) ||
                (isTorque && debug.HasFlagNoAlloc(PDControllerDebugFlags.LogTorque));

            if (logDebug)
            {
                LogTerms(error, errorVelocity, pEasing, pFraction, pEasingFactor, dEasing,
                    dFraction, dEasingFactor, pTerm, pClamped, pSlope, dTerm, dClamped, dSlope,
                    total, isTorque);
            }

            return total;
        }

        private static void LogTerms(Vector3 error, Vector3 errorVelocity, Vector3 pEasing,
            Vector3 pFraction, Vector3 pEasingFactor, Vector3 dEasing, Vector3 dFraction,
            Vector3 dEasingFactor, Vector3 pTerm, Vector3 pClamped, float pSlope, Vector3 dTerm,
            Vector3 dClamped, float dSlope, Vector3 total, bool isTorque)
        {
            bool isClamped = pTerm.magnitude > pClamped.magnitude ||
                dTerm.magnitude > dClamped.magnitude;

            // Only the error terms are angles. The P, D and total terms are torques in N·m, so
            // converting them would report them 57.3 times too large.
            string errorUnit = isTorque ? "deg" : "m";
            string outputUnit = isTorque ? "N·m" : "N";
            if (isTorque)
            {
                error *= Mathf.Rad2Deg;
                errorVelocity *= Mathf.Rad2Deg;
            }

            Debug.Log($"-=-=-=-=-PD-=-=-=-=-\n" +
                $"error ({errorUnit}): {error:F3} / {error.magnitude:F4}\n" +
                $"errorVelocity ({errorUnit}/s): {errorVelocity:F3} / {errorVelocity.magnitude:F4}\n" +
                $"P: easing {pEasing:F3} / fraction {pFraction:F2} => scale factor {pEasingFactor:F3}\n" +
                $"D: easing {dEasing:F3} / fraction {dFraction:F2} => scale factor {dEasingFactor:F3}\n" +
                $"Pterm ({outputUnit}): {pTerm:F3} => {pClamped:F3} / {pClamped.magnitude:F4} (slope: {pSlope})\n" +
                $"Dterm ({outputUnit}): {dTerm:F3} => {dClamped:F3} / {dClamped.magnitude:F4} (slope: {dSlope})\n" +
                $"isClamped: {isClamped}\n" +
                $"total ({outputUnit}): {total:F3} / {total.magnitude:F4}");
        }
    }
}
