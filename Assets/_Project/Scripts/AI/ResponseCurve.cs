// Скопировано из SCP:FM (Assets/Scripts/Simulation/AI) для курсовой. Развитие оригинала идёт в SCP:FM.
using System;
using UnityEngine;

namespace Simulation.AI
{
    public enum CurveType : byte
    {
        /// <summary>y = m·(x − c) + b</summary>
        Linear,
        /// <summary>y = m·(x − c)^k + b</summary>
        Polynomial,
        /// <summary>S-curve: y = k / (1 + e^(−m·(x − c))) + b. m is steepness, c the midpoint.</summary>
        Logistic,
        /// <summary>Inverse S-curve: y = ln(x′ / (1 − x′)) / m + 0.5 + b, where x′ = x − c + 0.5.</summary>
        Logit,
        /// <summary>y = 1 if x ≥ c else 0 (plus b).</summary>
        Step,
        /// <summary>y = b.</summary>
        Constant,
    }

    /// <summary>
    /// Maps a normalized input [0,1] to a utility score [0,1]. Plain data (no delegates),
    /// so considerations can be stored in assets and evaluated inside Burst jobs later.
    /// </summary>
    [Serializable]
    public struct ResponseCurve
    {
        public CurveType Type;
        /// <summary>m: slope / steepness.</summary>
        public float Slope;
        /// <summary>k: exponent for Polynomial, height for Logistic.</summary>
        public float Exponent;
        /// <summary>c: horizontal shift / midpoint / threshold.</summary>
        public float XShift;
        /// <summary>b: vertical shift.</summary>
        public float YShift;
        /// <summary>Use 1 − y.</summary>
        public bool Invert;

        public static ResponseCurve Linear(float slope = 1f, float yShift = 0f) =>
            new ResponseCurve { Type = CurveType.Linear, Slope = slope, YShift = yShift };

        public static ResponseCurve Polynomial(float exponent, float slope = 1f) =>
            new ResponseCurve { Type = CurveType.Polynomial, Slope = slope, Exponent = exponent };

        /// <summary>Rises from 0 to 1 around <paramref name="midpoint"/>. Larger steepness means sharper.</summary>
        public static ResponseCurve Logistic(float midpoint = 0.5f, float steepness = 10f) =>
            new ResponseCurve { Type = CurveType.Logistic, Slope = steepness, Exponent = 1f, XShift = midpoint };

        public static ResponseCurve Logit(float steepness = 5f) =>
            new ResponseCurve { Type = CurveType.Logit, Slope = steepness, XShift = 0.5f };

        public static ResponseCurve Step(float threshold) =>
            new ResponseCurve { Type = CurveType.Step, XShift = threshold };

        public static ResponseCurve Constant(float value) =>
            new ResponseCurve { Type = CurveType.Constant, YShift = value };

        public ResponseCurve Inverted()
        {
            ResponseCurve copy = this;
            copy.Invert = !copy.Invert;
            return copy;
        }

        public float Evaluate(float x)
        {
            x = Mathf.Clamp01(x);
            float y;
            switch (Type)
            {
                case CurveType.Linear:
                    y = Slope * (x - XShift) + YShift;
                    break;
                case CurveType.Polynomial:
                    y = Slope * Mathf.Pow(Mathf.Max(0f, x - XShift), Exponent) + YShift;
                    break;
                case CurveType.Logistic:
                    y = Exponent / (1f + Mathf.Exp(-Slope * (x - XShift))) + YShift;
                    break;
                case CurveType.Logit:
                {
                    float p = Mathf.Clamp(x - XShift + 0.5f, 0.0001f, 0.9999f);
                    y = Mathf.Log(p / (1f - p)) / Mathf.Max(0.0001f, Slope) + 0.5f + YShift;
                    break;
                }
                case CurveType.Step:
                    y = (x >= XShift ? 1f : 0f) + YShift;
                    break;
                default:
                    y = YShift;
                    break;
            }

            if (Invert)
                y = 1f - y;

            return float.IsNaN(y) ? 0f : Mathf.Clamp01(y);
        }
    }
}
