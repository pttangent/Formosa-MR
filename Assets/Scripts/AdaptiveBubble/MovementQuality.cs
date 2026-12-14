using System;
using System.Collections.Generic;
using UnityEngine;

namespace Formosa.MR.AdaptiveBubble
{
    /// <summary>
    /// Kinematic scores of one reach toward a bubble, each normalised to 0..1 where 1 = movement of a healthy reach
    /// (paper Eq. 3: K = mean of m1..m4).
    ///   m1 path   = straight-line distance / travelled path (longer detours lower it)
    ///   m2 smooth = 1 / number of speed peaks (one bell-shaped speed profile = 1)
    ///   m3 time   = expected time (reaction + distance / reference speed) / actual time
    ///   m4 speed  = peak speed / reference peak speed
    /// Reference speeds are per-patient settings (baseline), so a slow but steady patient is not penalised twice.
    /// </summary>
    public sealed class MovementQuality
    {
        [Serializable]
        public class Reference
        {
            public float reactionTime = 0.6f;   // s before the hand starts moving
            public float meanSpeed = 0.35f;     // m/s average reach speed of a good reach
            public float peakSpeed = 0.8f;      // m/s peak speed of a good reach
            public float minTrackedFraction = 0.6f;
            public float[] weights = { 1, 1, 1, 1 };
        }

        public struct Result
        {
            public float m1, m2, m3, m4, K;
            public bool valid;          // false: hand tracking too sparse to judge (no learning update)
            public float duration, path, straight, peak;
        }

        readonly List<Vector3> pos = new List<Vector3>();
        readonly List<float> time = new List<float>();
        int samples, tracked;
        Vector3 target;

        public void Begin(Vector3 targetPosition) { pos.Clear(); time.Clear(); samples = tracked = 0; target = targetPosition; }

        /// <summary>One frame: hand position when tracked (null when tracking is lost).</summary>
        public void Add(float t, Vector3? hand)
        {
            samples++;
            if (!hand.HasValue) return;
            tracked++;
            pos.Add(hand.Value); time.Add(t);
        }

        public Result Finish(float t, Reference r)
        {
            var res = new Result { valid = samples > 0 && tracked >= r.minTrackedFraction * samples && pos.Count >= 3 };
            res.duration = time.Count > 0 ? Mathf.Max(1e-3f, t - time[0]) : 0;
            if (!res.valid) return res;

            for (int i = 1; i < pos.Count; i++) res.path += (pos[i] - pos[i - 1]).magnitude;
            res.straight = Mathf.Max(0.01f, (target - pos[0]).magnitude);
            res.m1 = Mathf.Clamp01(res.straight / Mathf.Max(res.path, res.straight));

            // speed profile, lightly smoothed (3-tap) against tracking jitter
            var speed = new List<float>();
            for (int i = 1; i < pos.Count; i++) speed.Add((pos[i] - pos[i - 1]).magnitude / Mathf.Max(1e-3f, time[i] - time[i - 1]));
            var sm = new float[speed.Count];
            for (int i = 0; i < speed.Count; i++) sm[i] = (speed[Math.Max(0, i - 1)] + speed[i] + speed[Math.Min(speed.Count - 1, i + 1)]) / 3f;
            foreach (var v in sm) res.peak = Mathf.Max(res.peak, v);
            int peaks = 0;
            float floor = res.peak * 0.2f;   // ignore tremor-level wiggles
            for (int i = 1; i < sm.Length - 1; i++) if (sm[i] > floor && sm[i] >= sm[i - 1] && sm[i] > sm[i + 1]) peaks++;
            res.m2 = 1f / Mathf.Max(1, peaks);

            float expected = r.reactionTime + res.straight / r.meanSpeed;
            res.m3 = Mathf.Clamp01(expected / res.duration);
            res.m4 = Mathf.Clamp01(res.peak / r.peakSpeed);
            res.K = Combine(res.m1, res.m2, res.m3, res.m4, r.weights);
            return res;
        }

        public static float Combine(float m1, float m2, float m3, float m4, float[] w = null)
        {
            if (w == null || w.Length != 4) return (m1 + m2 + m3 + m4) / 4f;   // paper Eq. 3
            float s = w[0] + w[1] + w[2] + w[3];
            return s <= 0 ? 0 : (w[0] * m1 + w[1] * m2 + w[2] * m3 + w[3] * m4) / s;
        }
    }
}
