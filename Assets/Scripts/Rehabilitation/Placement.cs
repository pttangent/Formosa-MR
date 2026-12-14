using System;
using System.Collections.Generic;
using UnityEngine;

namespace Formosa.MR.Rehabilitation
{
    /// <summary>
    /// Therapist placement tools in table-local coordinates (x = patient's right, z = away from the patient, metres).
    /// Positions are relative to the table, so a saved arrangement still fits after re-calibration or on another table.
    /// </summary>
    public static class Placement
    {
        /// <summary>Sector angles of the reach envelope: −90° (patient's left) … +90° (right), 0° = straight ahead.</summary>
        public const int Sectors = 9;
        public static float SectorAngle(int i) => -90f + 180f * i / (Sectors - 1);

        public static int SectorOf(Vector2 fromOrigin)
        {
            float ang = Mathf.Atan2(fromOrigin.x, fromOrigin.y) * Mathf.Rad2Deg;   // 0 = +z
            return Mathf.Clamp(Mathf.RoundToInt((ang + 90f) / 180f * (Sectors - 1)), 0, Sectors - 1);
        }

        /// <summary>Reach distance in a direction (deg), interpolated between measured sectors; 0 where nothing was measured.</summary>
        public static float ReachAt(float[] sectors, float angleDeg)
        {
            float f = Mathf.Clamp((angleDeg + 90f) / 180f * (Sectors - 1), 0, Sectors - 1);
            int a = Mathf.FloorToInt(f), b = Mathf.Min(a + 1, Sectors - 1);
            float ra = sectors[a], rb = sectors[b];
            if (ra <= 0) return rb; if (rb <= 0) return ra;
            return Mathf.Lerp(ra, rb, f - a);
        }

        /// <summary>
        /// Graded positions for targets or objects (task-oriented training: direction × distance as % of measured reach).
        /// side: affected | unaffected | midline | cross (affected hand across the midline) | all.
        /// affectedSide: left | right (others treated as right).
        /// </summary>
        public static List<Vector2> Generate(Vector2 origin, float[] reach, float defaultReach, string side, string affectedSide,
                                             float percent, int count, Vector2 tableSize, int seed = 0)
        {
            var pts = new List<Vector2>();
            if (count < 1) return pts;
            float sign = affectedSide == "left" ? -1f : 1f;   // + = affected side
            float a0, a1;
            switch (side)
            {
                case "affected": a0 = 20; a1 = 75; break;
                case "unaffected": a0 = -75; a1 = -20; break;
                case "midline": a0 = -15; a1 = 15; break;
                case "cross": a0 = -60; a1 = -25; break;   // reaching toward the unaffected side
                default: a0 = -75; a1 = 75; break;
            }
            var rnd = new System.Random(seed);
            for (int i = 0; i < count; i++)
            {
                float t = count == 1 ? 0.5f : i / (count - 1f);
                float angle = sign * Mathf.Lerp(a0, a1, t) + (float)(rnd.NextDouble() - 0.5) * 4f;
                float r = ReachAt(reach, angle);
                if (r <= 0) r = defaultReach;
                float d = r * percent;
                var p = origin + new Vector2(Mathf.Sin(angle * Mathf.Deg2Rad), Mathf.Cos(angle * Mathf.Deg2Rad)) * d;
                // keep on the table top (5 cm margin)
                p.x = Mathf.Clamp(p.x, -tableSize.x / 2 + 0.05f, tableSize.x / 2 - 0.05f);
                p.y = Mathf.Clamp(p.y, -tableSize.y / 2 + 0.05f, tableSize.y / 2 - 0.05f);
                pts.Add(p);
            }
            return pts;
        }
    }

    /// <summary>Max reach per direction from the patient's sitting point, collected while the patient reaches out.</summary>
    public sealed class ReachEnvelope
    {
        public readonly float[] sectors = new float[Placement.Sectors];
        public Vector2 origin;

        public void Begin(Vector2 sittingPoint) { origin = sittingPoint; Array.Clear(sectors, 0, sectors.Length); }

        public void Add(Vector2 palmTableXZ)
        {
            var d = palmTableXZ - origin;
            if (d.y < -0.05f) return;   // behind the patient
            int s = Placement.SectorOf(d);
            sectors[s] = Mathf.Max(sectors[s], d.magnitude);
        }

        public float Max { get { float m = 0; foreach (var v in sectors) m = Mathf.Max(m, v); return m; } }
    }

    /// <summary>
    /// Compensatory trunk movement during reaching (leaning forward or sideways instead of extending the elbow).
    /// The headset position relative to a seated baseline is a proxy for trunk displacement.
    /// Hysteresis: "over" starts above the threshold and ends below 70 % of it.
    /// </summary>
    public sealed class TrunkMonitor
    {
        public float threshold = 0.06f;   // m
        public bool HasBaseline { get; private set; }
        public Vector2 Offset { get; private set; }   // x lateral, y forward (table frame)
        public bool Over { get; private set; }
        public int Events { get; private set; }
        Vector2 baseline;

        public void SetBaseline(Vector2 headTableXZ) { baseline = headTableXZ; HasBaseline = true; Over = false; Offset = Vector2.zero; }
        public void ResetEvents() => Events = 0;

        public void Update(Vector2 headTableXZ)
        {
            if (!HasBaseline) return;
            Offset = headTableXZ - baseline;
            float m = Offset.magnitude;
            if (!Over && m > threshold) { Over = true; Events++; }
            else if (Over && m < threshold * 0.7f) Over = false;
        }
    }

    [Serializable] public class PlacedItem { public string kind; public float x, z; }
    [Serializable] public class SavedLayout { public string name; public PlacedItem[] items = new PlacedItem[0]; public PlacedItem[] targets = new PlacedItem[0]; public string order = "sequence"; }
}
