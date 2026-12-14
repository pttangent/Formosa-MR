using System.Collections.Generic;
using Formosa.MR.HandTracking;
using UnityEngine;

namespace Formosa.MR.Rehabilitation
{
    /// <summary>
    /// Hand-on-table calibration. The therapist starts it, the patient rests the hand(s) flat on the table,
    /// palms are sampled while steady, and the table pose is fitted:
    ///   height = mean palm height - palm thickness; centre = hands midpoint (or the one hand) pushed back
    ///   to the table centre; yaw = perpendicular to the left-right hand line (both hands) or the head yaw.
    /// Modes: both_hands, one_hand (either hand, for a weak affected side), manual (place in front of the head).
    /// Stages: waiting_for_hands -> sampling -> review -> (confirm) done.
    /// </summary>
    public sealed class TableCalibrator
    {
        public const float PalmThickness = 0.025f;    // palm centre above the surface (m)
        public const float SampleSeconds = 2f;
        public const float MaxJitter = 0.02f;          // palms must stay within this radius while sampling (m)
        public const float TableDepthOffset = 0.18f;   // hands rest near the front edge; table centre is further away

        public string Stage { get; private set; } = "none";
        public string Mode { get; private set; } = "";
        public float Progress { get; private set; }
        public float Quality { get; private set; }
        public Pose Result { get; private set; }
        public Vector2 Size { get; private set; } = new Vector2(0.9f, 0.6f);
        public string Source { get; private set; } = "";   // scene | depth | hands | manual
        public string Error { get; private set; } = "";

        readonly List<Vector3> left = new List<Vector3>(), right = new List<Vector3>();
        float sampled;
        public string Cue { get; private set; }
        public Pose Preview { get; private set; }
        float tipSum;
        int tipCount;

        static bool FlatHand(HandSample h) => h.palmNormal == Vector3.zero ||
            (h.palmNormal.y < -.72f && h.grip < .45f && h.pinch < .6f);

        void SampleTip(HandSample h)
        {
            if (h.palmNormal == Vector3.zero || Mathf.Abs(h.palm.y-h.indexTip.y-.017f) > .022f) return;
            tipSum += h.indexTip.y - SurfaceRefiner.TipRadius;
            tipCount++;
        }
        Pose head;

        public void Begin(string mode, Pose headPose)
        {
            Cue = "雙手攤開，掌心朝下平放";
            tipSum = 0; tipCount = 0;
            Mode = mode; head = headPose; Error = ""; Size = new Vector2(0.9f, 0.6f);
            left.Clear(); right.Clear(); sampled = 0; Progress = 0; Quality = 0;
            Source = mode == "manual" ? "manual" : "hands";
            if (mode == "auto") { Stage = "detecting"; Source = ""; return; }
            if (mode == "manual")
            {
                var fwd = Flat(head.forward);
                Result = new Pose(head.position + fwd * 0.45f + Vector3.down * 0.45f, Quaternion.LookRotation(fwd));
                Quality = 1; Progress = 1; Stage = "review";
                return;
            }
            Stage = "waiting_for_hands";
        }

        /// <summary>Auto mode: the detector found a table (scene model or depth).</summary>
        public void AcceptDetected(Pose pose, Vector2 size, float quality, string source)
        {
            if (Stage != "detecting") return;
            Result = pose; Size = size; Quality = quality; Source = source; Progress = 1; Stage = "review";
        }

        /// <summary>Auto mode found nothing: fall back to the hand calibration the therapist picks next.</summary>
        public void FailDetected(string reason)
        {
            if (Stage != "detecting") return;
            Error = reason; Stage = "none";
        }

        public void Cancel() { Stage = Stage == "done" ? "done" : "none"; }

        public void Confirm() { if (Stage == "review") Stage = "done"; }

        public void Tick(IHandSource hands, float dt)
        {
            if (Stage != "waiting_for_hands" && Stage != "sampling") return;
            bool l = hands.TryGetPalm(Side.Left, out var pl), r = hands.TryGetPalm(Side.Right, out var pr);
            bool ready = Mode == "both_hands" ? l && r : l || r;
            if (!ready) { Cue = "請將雙手放在視野內"; Restart(); return; }
            if (Mode == "both_hands")
            {
                if (!hands.TryGetHand(Side.Left,out var a) || !hands.TryGetHand(Side.Right,out var b) ||
                    !FlatHand(a) || !FlatHand(b) || Mathf.Abs(pl.y-pr.y) > .04f || Vector3.Distance(pl,pr) < .08f)
                {
                    Cue = "雙手分開，掌心朝下平放";
                    Restart();
                    return;
                }
                SampleTip(a); SampleTip(b);
            }

            if (Mode == "both_hands") { left.Add(pl); right.Add(pr); }
            else left.Add(l && r ? (pl.y <= pr.y ? pl : pr) : l ? pl : pr);   // one hand: the one resting lower
            // hands moved: start over so only a steady posture is used
            if (Spread(left) > MaxJitter || Spread(right) > MaxJitter) { Cue = "請保持雙手不動"; Restart(); return; }

            Cue = "保持平放，正在校準";
            Preview = Fit(left, Mode == "both_hands" ? right : null, head);
            if (tipCount > 0)
            {
                var p = Preview.position;
                p.y = tipSum / tipCount;
                Preview = new Pose(p, Preview.rotation);
            }
            Stage = "sampling";
            sampled += dt;
            Progress = Mathf.Clamp01(sampled / SampleSeconds);
            if (sampled < SampleSeconds) return;

            Result = Preview;
            float jitter = Mathf.Max(Spread(left), Spread(right));
            Quality = Mathf.Clamp01(1f - jitter / MaxJitter);
            if (Mode == "both_hands")
            {
                // tilt between the hands lowers confidence (table should be level)
                float dh = Mathf.Abs(Mean(left).y - Mean(right).y);
                Quality *= Mathf.Clamp01(1f - dh / 0.05f);
            }
            Stage = "review";
        }

        void Restart()
        {
            tipSum = 0; tipCount = 0;
            left.Clear(); right.Clear(); sampled = 0; Progress = 0;
            Stage = "waiting_for_hands";
        }

        public static Pose Fit(List<Vector3> a, List<Vector3> b, Pose headPose)
        {
            var ma = Mean(a);
            Vector3 centre; Vector3 forward;
            if (b != null && b.Count > 0)
            {
                var mb = Mean(b);   // a = left, b = right
                centre = (ma + mb) * 0.5f;
                var across = Flat(mb - ma);
                forward = across.sqrMagnitude > 1e-4f ? Vector3.Cross(across.normalized, Vector3.up) * -1f : Flat(headPose.forward);
                // keep forward pointing away from the patient
                if (Vector3.Dot(forward, Flat(headPose.forward)) < 0) forward = -forward;
                centre.y = Mathf.Min(ma.y, mb.y);
            }
            else
            {
                centre = ma;
                forward = Flat(headPose.forward);
            }
            centre.y -= PalmThickness;
            centre += forward * TableDepthOffset;
            return new Pose(centre, Quaternion.LookRotation(forward, Vector3.up));
        }

        static Vector3 Flat(Vector3 v) { v.y = 0; return v.sqrMagnitude < 1e-6f ? Vector3.forward : v.normalized; }

        static Vector3 Mean(List<Vector3> pts)
        {
            if (pts.Count == 0) return Vector3.zero;
            var s = Vector3.zero; foreach (var p in pts) s += p; return s / pts.Count;
        }

        static float Spread(List<Vector3> pts)
        {
            if (pts.Count < 2) return 0;
            var m = Mean(pts); float max = 0;
            foreach (var p in pts) max = Mathf.Max(max, (p - m).magnitude);
            return max;
        }
    }
}
