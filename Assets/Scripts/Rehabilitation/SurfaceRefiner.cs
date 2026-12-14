using System.Collections.Generic;
using Formosa.MR.HandTracking;
using UnityEngine;

namespace Formosa.MR.Rehabilitation
{
    /// <summary>
    /// Keeps the virtual table top on the real one after calibration. Automatic detection and palm calibration can be
    /// 1–3 cm off (objects then look sunk into, or floating over, the table). When a hand rests flat on the table
    /// (palm low and still) its index fingertip is on the real surface, so the fingertip heights tell the error.
    /// </summary>
    public sealed class SurfaceRefiner
    {
        public const float TipRadius = 0.008f;     // fingertip joint above the contact point (m)
        public const float MaxPalm = 0.06f;        // palm this low = hand resting on the table
        public const float MaxTip = 0.045f;        // tip further than this from the virtual surface is not counted
        public const float MaxSpeed = 0.05f;       // m/s
        public const int Window = 40;
        public const float Deadband = 0.006f;      // smaller errors are left alone

        readonly List<float> samples = new List<float>();
        readonly Vector3[] lastTip = new Vector3[2];
        readonly bool[] hadTip = new bool[2];
        public int Corrections { get; private set; }
        public float TotalShift { get; private set; }

        public void Reset() { samples.Clear(); hadTip[0] = hadTip[1] = false; }

        /// <summary>Returns the height correction (m, along table up) to apply now, or 0.</summary>
        public float Step(IHandSource hands, Transform table, Vector2 tableSize, float dt)
        {
            if (hands == null || !table || dt <= 0) return 0;
            for (int i = 0; i < 2; i++)
            {
                if (!hands.TryGetHand((Side)i, out var h)) { hadTip[i] = false; continue; }
                var tip = table.InverseTransformPoint(h.indexTip);
                var palm = table.InverseTransformPoint(h.palm);
                float speed = hadTip[i] ? (h.indexTip - lastTip[i]).magnitude / dt : 1f;
                lastTip[i] = h.indexTip; hadTip[i] = true;
                bool onTable = Mathf.Abs(tip.x) < tableSize.x * 0.5f && Mathf.Abs(tip.z) < tableSize.y * 0.5f;
                if (onTable && speed < MaxSpeed && palm.y < MaxPalm && tip.y > -MaxTip && tip.y < MaxTip && palm.y > tip.y)
                    samples.Add(tip.y - TipRadius);
            }
            if (samples.Count < Window) return 0;
            samples.Sort();
            float err = samples[samples.Count / 4];   // lower quartile: fingers resting, not lifted
            samples.Clear();
            if (Mathf.Abs(err) < Deadband) return 0;
            float shift = Mathf.Clamp(err, -0.03f, 0.03f);
            Corrections++; TotalShift += shift;
            return shift;
        }
    }
}
