using UnityEngine;

namespace Formosa.MR.HandTracking
{
    public enum Side { Left = 0, Right = 1 }

    /// <summary>One tracked hand: palm pose, pinch point and how closed the hand is.</summary>
    public struct HandSample
    {
        public Vector3 palm;            // palm centre (world)
        public Quaternion rotation;     // palm orientation (world)
        public Vector3 pinchPoint;      // midpoint of thumb tip and index tip (world)
        public Vector3 indexTip;        // index fingertip (world) — pokes menu buttons
        public float pinch;             // 0 open .. 1 thumb and index touching
        public float grip;              // 0 open hand .. 1 fist (mean finger curl)
    }

    /// <summary>Implemented by the Meta hand-tracking reader and by the simulator.</summary>
    public interface IHandSource
    {
        bool TryGetPalm(Side side, out Vector3 worldPosition);
        bool TryGetHand(Side side, out HandSample sample);
    }

    public static class HandMath
    {
        /// <summary>Finger curl from fingertip-to-palm distance, normalised by hand size (palm-to-middle-tip when open ≈ 0.09 m).</summary>
        public static float Curl(float tipToPalm, float handScale = 1f)
        {
            const float open = 0.085f, closed = 0.035f;
            return Mathf.Clamp01((open * handScale - tipToPalm) / ((open - closed) * handScale));
        }

        /// <summary>Pinch from thumb-tip to index-tip distance: 1 at ≤ 1 cm, 0 at ≥ 6 cm.</summary>
        public static float Pinch(float thumbToIndex, float handScale = 1f) =>
            Mathf.Clamp01((0.06f * handScale - thumbToIndex) / (0.05f * handScale));
    }
}
