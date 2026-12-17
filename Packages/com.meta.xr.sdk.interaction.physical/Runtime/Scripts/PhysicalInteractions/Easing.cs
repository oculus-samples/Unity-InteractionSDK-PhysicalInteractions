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
    /// Interpolation curves. EaseIn starts slow, EaseOut ends slow, EaseInOut is slow at both ends;
    /// Quadratic through Quintic are progressively more pronounced.
    /// </summary>
    /// <remarks>
    /// Declaration order is significant — these are serialized by ordinal, so inserting or removing
    /// a member silently repoints existing authored data at a different curve.
    /// </remarks>
    public enum EasingFunction
    {
        /// <summary>Constant rate of change (no easing).</summary>
        Linear,

        /// <summary>Gentle acceleration at the start.</summary>
        SmoothEaseIn,
        /// <summary>Moderate acceleration at the start.</summary>
        QuadraticEaseIn,
        /// <summary>Pronounced acceleration at the start.</summary>
        CubicEaseIn,
        /// <summary>Strong acceleration at the start.</summary>
        QuarticEaseIn,
        /// <summary>Very strong acceleration at the start.</summary>
        QuinticEaseIn,
        /// <summary>Natural, wave-based acceleration at the start.</summary>
        SineEaseIn,
        /// <summary>Very gradual start with circular arc.</summary>
        CircularEaseIn,
        /// <summary>Dramatic acceleration at the start.</summary>
        ExponentialEaseIn,

        /// <summary>Gentle deceleration at the end.</summary>
        SmoothEaseOut,
        /// <summary>Moderate deceleration at the end.</summary>
        QuadraticEaseOut,
        /// <summary>Pronounced deceleration at the end.</summary>
        CubicEaseOut,
        /// <summary>Strong deceleration at the end.</summary>
        QuarticEaseOut,
        /// <summary>Very strong deceleration at the end.</summary>
        QuinticEaseOut,
        /// <summary>Natural, wave-based deceleration at the end.</summary>
        SineEaseOut,
        /// <summary>Very gradual ending with circular arc.</summary>
        CircularEaseOut,
        /// <summary>Dramatic deceleration at the end.</summary>
        ExponentialEaseOut,

        /// <summary>Gentle acceleration and deceleration (s-curve).</summary>
        SmoothEaseInOut,
        /// <summary>Moderate s-curve.</summary>
        QuadraticEaseInOut,
        /// <summary>Pronounced s-curve.</summary>
        CubicEaseInOut,
        /// <summary>Strong s-curve.</summary>
        QuarticEaseInOut,
        /// <summary>Very strong s-curve.</summary>
        QuinticEaseInOut,
        /// <summary>Natural, wave-based s-curve.</summary>
        SineEaseInOut,
        /// <summary>Symmetrical s-curve with circular arcs.</summary>
        CircularEaseInOut,
        /// <summary>Dramatic s-curve with sharp middle transition.</summary>
        ExponentialEaseInOut,

        /// <summary>Rises to a peak at 25%, then falls back to 0. Quick spike.</summary>
        SmoothEaseInOutFalloff25,
        /// <summary>Rises to a peak at 50%, then falls back to 0. Symmetrical pulse.</summary>
        SmoothEaseInOutFalloff50,
        /// <summary>Rises to a peak at 75%, then falls back to 0. Charge-up and release.</summary>
        SmoothEaseInOutFalloff75,
    }

    /// <summary>
    /// Easing curves over a progress value in [0, 1].
    /// </summary>
    /// <remarks>
    /// Use <see cref="Evaluate"/> when the curve is chosen at runtime; call a specific method
    /// directly when it is known at compile time.
    /// </remarks>
    public static class Easing
    {
        public static float Evaluate(this EasingFunction function, float p) =>
            function switch
            {
                EasingFunction.Linear => Linear(p),
                EasingFunction.SmoothEaseIn => SmoothEaseIn(p),
                EasingFunction.QuadraticEaseIn => QuadraticEaseIn(p),
                EasingFunction.CubicEaseIn => CubicEaseIn(p),
                EasingFunction.QuarticEaseIn => QuarticEaseIn(p),
                EasingFunction.QuinticEaseIn => QuinticEaseIn(p),
                EasingFunction.SineEaseIn => SineEaseIn(p),
                EasingFunction.CircularEaseIn => CircularEaseIn(p),
                EasingFunction.ExponentialEaseIn => ExponentialEaseIn(p),
                EasingFunction.SmoothEaseOut => SmoothEaseOut(p),
                EasingFunction.QuadraticEaseOut => QuadraticEaseOut(p),
                EasingFunction.CubicEaseOut => CubicEaseOut(p),
                EasingFunction.QuarticEaseOut => QuarticEaseOut(p),
                EasingFunction.QuinticEaseOut => QuinticEaseOut(p),
                EasingFunction.SineEaseOut => SineEaseOut(p),
                EasingFunction.CircularEaseOut => CircularEaseOut(p),
                EasingFunction.ExponentialEaseOut => ExponentialEaseOut(p),
                EasingFunction.SmoothEaseInOut => SmoothEaseInOut(p),
                EasingFunction.QuadraticEaseInOut => QuadraticEaseInOut(p),
                EasingFunction.CubicEaseInOut => CubicEaseInOut(p),
                EasingFunction.QuarticEaseInOut => QuarticEaseInOut(p),
                EasingFunction.QuinticEaseInOut => QuinticEaseInOut(p),
                EasingFunction.SineEaseInOut => SineEaseInOut(p),
                EasingFunction.CircularEaseInOut => CircularEaseInOut(p),
                EasingFunction.ExponentialEaseInOut => ExponentialEaseInOut(p),
                EasingFunction.SmoothEaseInOutFalloff25 => SmoothEaseInOutFalloff25(p),
                EasingFunction.SmoothEaseInOutFalloff50 => SmoothEaseInOutFalloff50(p),
                EasingFunction.SmoothEaseInOutFalloff75 => SmoothEaseInOutFalloff75(p),
                _ => throw new ArgumentOutOfRangeException(nameof(function), function, null)
            };

        public static float Linear(float p) => p;

        public static float SmoothEaseIn(float p) => 2f * SmoothEaseInOut(p / 2f);

        public static float QuadraticEaseIn(float p) => p * p;

        public static float CubicEaseIn(float p) => p * p * p;

        public static float QuarticEaseIn(float p) => p * p * p * p;

        public static float QuinticEaseIn(float p) => p * p * p * p * p;

        public static float SineEaseIn(float p) => Mathf.Sin((p - 1) * Mathf.PI / 2f) + 1;

        public static float CircularEaseIn(float p) => 1 - Mathf.Sqrt(1 - (p * p));

        public static float ExponentialEaseIn(float p) =>
            (p == 0.0f) ? p : Mathf.Pow(2, 10 * (p - 1));

        public static float SmoothEaseOut(float p) => 2f * SmoothEaseInOut((1f + p) / 2f) - 1f;

        public static float QuadraticEaseOut(float p) => -(p * (p - 2));

        public static float CubicEaseOut(float p)
        {
            float f = p - 1;
            return f * f * f + 1;
        }

        public static float QuarticEaseOut(float p)
        {
            float f = p - 1;
            return f * f * f * (1 - p) + 1;
        }

        public static float QuinticEaseOut(float p)
        {
            float f = p - 1;
            return f * f * f * f * f + 1;
        }

        public static float SineEaseOut(float p) => Mathf.Sin(p * Mathf.PI / 2f);

        public static float CircularEaseOut(float p) => Mathf.Sqrt((2 - p) * p);

        public static float ExponentialEaseOut(float p) =>
            (p == 1.0f) ? p : 1 - Mathf.Pow(2, -10 * p);

        public static float SmoothEaseInOut(float p) => p * p * (3f - 2f * p);

        public static float QuadraticEaseInOut(float p) =>
            p < 0.5f ? 2 * p * p : (-2 * p * p) + (4 * p) - 1;

        public static float CubicEaseInOut(float p)
        {
            if (p < 0.5f)
            {
                return 4 * p * p * p;
            }

            float f = (2 * p) - 2;
            return 0.5f * f * f * f + 1;
        }

        public static float QuarticEaseInOut(float p)
        {
            if (p < 0.5f)
            {
                return 8 * p * p * p * p;
            }

            float f = p - 1;
            return -8 * f * f * f * f + 1;
        }

        public static float QuinticEaseInOut(float p)
        {
            if (p < 0.5f)
            {
                return 16 * p * p * p * p * p;
            }

            float f = (2 * p) - 2;
            return 0.5f * f * f * f * f * f + 1;
        }

        public static float SineEaseInOut(float p) => 0.5f * (1 - Mathf.Cos(p * Mathf.PI));

        public static float CircularEaseInOut(float p) =>
            p < 0.5f
                ? 0.5f * (1 - Mathf.Sqrt(1 - 4 * (p * p)))
                : 0.5f * (Mathf.Sqrt(-((2 * p) - 3) * ((2 * p) - 1)) + 1);

        public static float ExponentialEaseInOut(float p)
        {
            if (p == 0.0f || p == 1.0f)
            {
                return p;
            }

            if (p < 0.5f)
            {
                return 0.5f * Mathf.Pow(2, (20 * p) - 10);
            }

            return -0.5f * Mathf.Pow(2, (-20 * p) + 10) + 1;
        }

        public static float SmoothEaseInOutFalloff25(float p) =>
            SmoothEaseInOutFalloffCommon(p, 0.25f);

        public static float SmoothEaseInOutFalloff50(float p) =>
            SmoothEaseInOutFalloffCommon(p, 0.5f);

        public static float SmoothEaseInOutFalloff75(float p) =>
            SmoothEaseInOutFalloffCommon(p, 0.75f);

        /// <summary>
        /// Rises to 1 at <paramref name="peak"/>, then falls back to 0.
        /// </summary>
        public static float SmoothEaseInOutFalloffCommon(float p, float peak) =>
            p < peak
                ? SmoothEaseInOut(p / peak)
                : 1.0f - SmoothEaseInOut((p - peak) / (1.0f - peak));
    }
}
