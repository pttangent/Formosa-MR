using System;

namespace Formosa.MR.AdaptiveBubble
{
    /// <summary>
    /// Headless patient for testing bubble policies without a headset (paper "Simulation" section).
    /// Zones follow the authors' code for the 8 × 8 × 4 grid: zone 1 = upper-right-far corner x,y ∈ {6,7}, z ∈ {2,3};
    /// zone 2 = the 12 cells wrapping it; zone 3 = everything else. Kinematics per day follow Tables 2 and 3.
    /// </summary>
    public sealed class SimulatedPatient
    {
        public Func<int, int, BubbleOutcome> Respond;   // (day 1-based, cell) -> outcome
        public readonly WorkspaceGrid grid;
        SimulatedPatient(WorkspaceGrid g) { grid = g; }

        public static int PaperZone(WorkspaceGrid g, int cell)
        {
            var c = g.Coord(cell);
            bool hx = c.x >= 6, hy = c.y >= 6, hz = c.z >= 2;
            if (hx && hy && hz) return 1;
            if (hx && c.y == 5 && hz || hx && hy && c.z == 1 || c.x == 5 && hy && hz) return 2;
            return 3;
        }

        static BubbleOutcome Pop(float m1, float m2, float m3, float m4) => BubbleOutcome.Pop(MovementQuality.Combine(m1, m2, m3, m4));
        static float Range(Random r, float a, float b) => a + (float)r.NextDouble() * (b - a);

        /// <summary>Test case 1 (John, stroke): improves on day 4, mild fatigue from day 7.</summary>
        public static SimulatedPatient PaperCase1(int seed = 1)
        {
            var g = new WorkspaceGrid(8, 8, 4); var p = new SimulatedPatient(g); var rnd = new Random(seed);
            var easy = new float[g.Count];
            for (int i = 0; i < easy.Length; i++) easy[i] = Range(rnd, 0.8f, 0.9f);   // zone 3 per-cell, fixed like the csv
            p.Respond = (day, cell) =>
            {
                int z = PaperZone(g, cell);
                if (z == 3) return BubbleOutcome.Pop(easy[cell]);
                if (day <= 3) return z == 1 ? BubbleOutcome.Miss() : Pop(0.3f, 0.5f, 0.7f, 0.6f);
                if (day <= 6) return z == 1 ? Pop(0.4f, 0.4f, 0.4f, 0.4f) : Pop(0.6f, 0.8f, 0.8f, 0.9f);
                return z == 1 ? Pop(0.4f, 0.4f, 0.4f, 0.4f) : Pop(0.6f, 0.6f, 0.6f, 0.6f);
            };
            return p;
        }

        /// <summary>Test case 2 (Mary, frozen shoulder): pain flare on days 4–6, back to baseline on days 7–10.</summary>
        public static SimulatedPatient PaperCase2(int seed = 2)
        {
            var g = new WorkspaceGrid(8, 8, 4); var p = new SimulatedPatient(g); var rnd = new Random(seed);
            var easy = new float[g.Count]; var hard = new float[g.Count];
            for (int i = 0; i < easy.Length; i++) { easy[i] = Range(rnd, 0.8f, 0.9f); hard[i] = easy[i] * 0.3f; }
            p.Respond = (day, cell) =>
            {
                int z = PaperZone(g, cell);
                bool flare = day >= 4 && day <= 6;
                if (z == 1) return BubbleOutcome.Miss();
                if (z == 2) return flare ? BubbleOutcome.Miss() : Pop(0.3f, 0.5f, 0.7f, 0.6f);
                return BubbleOutcome.Pop(flare ? hard[cell] : easy[cell]);
            };
            return p;
        }

        /// <summary>Generic patient: per-cell reach ability 0..1 (≤ 0.3 cannot reach; 0.3–0.8 reaches with K = ability).</summary>
        public static SimulatedPatient FromAbility(WorkspaceGrid g, Func<int, int, float> ability, Func<int, bool> trackingLost = null)
        {
            var p = new SimulatedPatient(g);
            int n = 0;
            p.Respond = (day, cell) =>
            {
                n++;
                if (trackingLost != null && trackingLost(n)) return BubbleOutcome.Invalid();
                float a = ability(day, cell);
                return a <= 0.3f ? BubbleOutcome.Miss() : BubbleOutcome.Pop(Math.Min(0.95f, a));
            };
            return p;
        }

        /// <summary>Runs days × bubbles; returns shows[day, cell]. Policy state carries over between days (as in the paper).</summary>
        public int[,] Run(IBubblePolicy policy, int days, int bubblesPerDay, int seed, Action<int, int, BubbleOutcome, float> onBubble = null)
        {
            var rng = new Random(seed);
            var shows = new int[days, grid.Count];
            for (int d = 0; d < days; d++)
            {
                int cell = policy.First(rng);
                for (int b = 0; b < bubblesPerDay; b++)
                {
                    shows[d, cell]++;
                    var o = Respond(d + 1, cell);
                    float r = policy.Report(cell, o);
                    onBubble?.Invoke(d + 1, cell, o, r);
                    cell = policy.Next(rng);
                }
            }
            return shows;
        }
    }
}
