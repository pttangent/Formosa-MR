using System.Collections.Generic;
using UnityEngine;

namespace Formosa.MR.Rehabilitation
{
    /// <summary>
    /// Automatic table finding without the patient's hands:
    ///  1. Scene model (MRUK TABLE anchors from the headset's Space Setup): pick the table in front of the patient.
    ///  2. Depth API: rays fanned forward-down from the head hit real surfaces; upward-facing hits are binned by height,
    ///     the strongest bin below the head is the table top.
    /// Results are table poses on the surface with +z pointing away from the patient. Pure math, unit tested.
    /// </summary>
    public static class TableDetection
    {
        public struct SceneTable { public Pose pose; public Vector2 size; }   // MRUK: plane centre, z = up normal, rect in local xy
        public struct Result { public Pose pose; public Vector2 size; public float quality; public string source; }

        public const float MinDrop = 0.25f, MaxDrop = 1.0f;   // table top this far below the eyes (seated or standing)
        public const float MaxReach = 1.5f;                   // horizontal distance from the head

        public static bool FromSceneTables(IList<SceneTable> tables, Pose head, out Result result)
        {
            result = default;
            var fwd = Flat(head.forward);
            float best = float.MaxValue;
            foreach (var t in tables)
            {
                var c = t.pose.position;
                float drop = head.position.y - c.y;
                var to = c - head.position; to.y = 0;
                float dist = to.magnitude;
                if (drop < MinDrop || drop > MaxDrop || dist > MaxReach + Mathf.Max(t.size.x, t.size.y) * 0.5f) continue;
                if (dist > 0.05f && Vector3.Dot(to / dist, fwd) < 0.2f) continue;   // behind or beside the patient
                // rank by distance from the patient, small penalty for looking off-axis
                float score = dist + (1f - Vector3.Dot(dist > 0.05f ? to / dist : fwd, fwd)) * 0.5f;
                if (score >= best) continue;
                best = score;
                result = new Result { pose = OrientToward(c, t.pose.rotation, t.size, head, out var size), size = size, quality = 1f, source = "scene" };
            }
            return best < float.MaxValue;
        }

        /// <summary>Orients the plane so +z faces away from the patient; swaps width/depth to match.</summary>
        static Pose OrientToward(Vector3 centre, Quaternion planeRot, Vector2 rect, Pose head, out Vector2 size)
        {
            var ax = Flat(planeRot * Vector3.right);   // rect x axis on the floor plane
            var ay = Flat(planeRot * Vector3.up);      // rect y axis on the floor plane
            var fwd = Flat(head.forward);
            Vector3 forward; 
            if (Mathf.Abs(Vector3.Dot(ax, fwd)) > Mathf.Abs(Vector3.Dot(ay, fwd))) { forward = ax; size = new Vector2(rect.y, rect.x); }
            else { forward = ay; size = rect; }
            if (Vector3.Dot(forward, fwd) < 0) forward = -forward;
            return new Pose(centre, Quaternion.LookRotation(forward, Vector3.up));
        }

        public const float BinSize = 0.01f;
        public const int MinHits = 12;

        /// <summary>Depth samples (point, normal) → table top. The table centre is the middle of the strongest surface patch.</summary>
        public static bool FromDepthHits(IList<Vector3> points, IList<Vector3> normals, Pose head, out Result result)
        {
            result = default;
            var bins = new Dictionary<int, List<Vector3>>();
            int candidates = 0;
            for (int i = 0; i < points.Count; i++)
            {
                if (normals[i].y < 0.9f) continue;                       // not horizontal
                float drop = head.position.y - points[i].y;
                if (drop < MinDrop || drop > MaxDrop) continue;           // floor / shelf / above eyes
                var flat = points[i] - head.position; flat.y = 0;
                if (flat.magnitude > MaxReach) continue;
                candidates++;
                int k = Mathf.RoundToInt(points[i].y / BinSize);
                if (!bins.TryGetValue(k, out var l)) bins[k] = l = new List<Vector3>();
                l.Add(points[i]);
            }
            // merge each bin with its neighbours (depth noise spreads a flat top over ~2 cm)
            int bestKey = 0, bestCount = 0;
            foreach (var k in bins.Keys)
            {
                int c = Count(bins, k - 1) + Count(bins, k) + Count(bins, k + 1);
                if (c > bestCount || c == bestCount && k > bestKey) { bestCount = c; bestKey = k; }
            }
            if (bestCount < MinHits) return false;

            var inliers = new List<Vector3>();
            for (int k = bestKey - 1; k <= bestKey + 1; k++) if (bins.TryGetValue(k, out var l)) inliers.AddRange(l);
            float y = 0; foreach (var p in inliers) y += p.y; y /= inliers.Count;

            // table frame: patient's forward; extent from robust percentiles of the inlier patch
            var fwd = Flat(head.forward);
            var right = Vector3.Cross(Vector3.up, fwd);
            var xs = new List<float>(); var zs = new List<float>();
            foreach (var p in inliers) { var d = p - head.position; xs.Add(Vector3.Dot(d, right)); zs.Add(Vector3.Dot(d, fwd)); }
            xs.Sort(); zs.Sort();
            float x0 = Pct(xs, 0.05f), x1 = Pct(xs, 0.95f), z0 = Pct(zs, 0.05f), z1 = Pct(zs, 0.95f);
            var centre = head.position + right * ((x0 + x1) * 0.5f) + fwd * ((z0 + z1) * 0.5f);
            centre.y = y;
            result = new Result
            {
                pose = new Pose(centre, Quaternion.LookRotation(fwd, Vector3.up)),
                size = new Vector2(Mathf.Max(0.2f, x1 - x0), Mathf.Max(0.2f, z1 - z0)),
                quality = Mathf.Clamp01((float)inliers.Count / Mathf.Max(1, candidates)) * Mathf.Clamp01(inliers.Count / 40f),
                source = "depth",
            };
            return true;
        }

        /// <summary>Ray directions fanned forward-down from the head (yaw only, so head pitch does not matter).</summary>
        public static List<Vector3> FanDirections(Pose head, int cols = 9, int rows = 7)
        {
            var list = new List<Vector3>();
            var yaw = Quaternion.LookRotation(Flat(head.forward), Vector3.up);
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < cols; c++)
                {
                    float pitch = Mathf.Lerp(20f, 70f, rows == 1 ? 0.5f : r / (rows - 1f));     // degrees below horizontal
                    float yawOff = Mathf.Lerp(-35f, 35f, cols == 1 ? 0.5f : c / (cols - 1f));
                    list.Add(yaw * Quaternion.Euler(pitch, yawOff, 0) * Vector3.forward);
                }
            return list;
        }

        static int Count(Dictionary<int, List<Vector3>> b, int k) => b.TryGetValue(k, out var l) ? l.Count : 0;
        static float Pct(List<float> sorted, float q) => sorted[Mathf.Clamp(Mathf.RoundToInt(q * (sorted.Count - 1)), 0, sorted.Count - 1)];
        static Vector3 Flat(Vector3 v) { v.y = 0; return v.sqrMagnitude < 1e-6f ? Vector3.forward : v.normalized; }
    }
}
