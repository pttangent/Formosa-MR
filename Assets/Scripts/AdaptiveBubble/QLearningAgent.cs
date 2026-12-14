using System;
using UnityEngine;

namespace Formosa.MR.AdaptiveBubble
{
    /// <summary>
    /// Tabular Q-learning over bubble cells (Pelosi et al., Sci Rep 2024; authors' code github.com/anatdhn/RLSimulaton).
    ///   state = cell of the current bubble, action = move to a neighbouring cell, reward = patient's outcome on the
    ///   bubble that action produced. Out-of-grid actions start at −100 and are never taken.
    /// Two parameter sets:
    ///   Paper   — α 0.4, γ 1, ε = clamp(10000 / (steps · total reward), 0.3, 0.5) starting at 0.9, and the authors' update
    ///             Q ← (1−α)Q + α(r + γ·maxQ' − Q) so the published simulation can be reproduced.
    ///   Product — α 0.3, γ 0.9, fixed ε (default 0.2), textbook update Q ← Q + α(r + γ·maxQ' − Q), maxQ' over safe actions only.
    /// Product values are engineering defaults to be validated, not study results.
    /// </summary>
    public sealed class QLearningAgent
    {
        [Serializable]
        public class Params
        {
            public bool paper;
            public float alpha = 0.3f, gamma = 0.9f, epsilon = 0.2f;
            public static Params Paper() => new Params { paper = true, alpha = 0.4f, gamma = 1f, epsilon = 0.9f };
            public static Params Product(float epsilon = 0.2f) => new Params { alpha = 0.3f, gamma = 0.9f, epsilon = epsilon };
        }

        public const float Invalid = -100f;
        public const float PaperExplorationRate = 10000f;

        public readonly WorkspaceGrid grid;
        public readonly float[] q;            // [cell * 6 + action]
        public Params P;
        public float Epsilon { get; private set; }
        public int Steps { get; private set; }
        public float TotalReward { get; private set; }

        public QLearningAgent(WorkspaceGrid grid, Params p)
        {
            this.grid = grid; P = p;
            q = new float[grid.Count * WorkspaceGrid.ActionCount];
            Reset();
        }

        public void Reset()
        {
            for (int c = 0; c < grid.Count; c++)
                for (int a = 0; a < WorkspaceGrid.ActionCount; a++)
                    q[c * 6 + a] = grid.Move(c, (WorkspaceGrid.Action)a) < 0 ? Invalid : 0f;
            Steps = 0; TotalReward = 0; Epsilon = P.epsilon;
        }

        public float Q(int cell, int a) => q[cell * 6 + a];

        /// <summary>Highest Q among actions allowed by <paramref name="ok"/> (all in-grid actions when null).</summary>
        public float MaxQ(int cell, Func<int, bool> ok = null)
        {
            float best = float.NegativeInfinity;
            for (int a = 0; a < 6; a++)
            {
                int to = grid.Move(cell, (WorkspaceGrid.Action)a);
                if (to < 0 && !P.paper) continue;
                if (to >= 0 && ok != null && !ok(to)) continue;
                best = Mathf.Max(best, q[cell * 6 + a]);
            }
            return float.IsNegativeInfinity(best) ? 0f : best;
        }

        /// <summary>Best cell value for heatmaps: max over in-grid actions.</summary>
        public float CellValue(int cell) => MaxQ(cell);

        /// <summary>Paper's day start: the cell holding the single largest Q-value (ties → lowest index).</summary>
        public int BestStartCell(Func<int, bool> ok = null)
        {
            int best = -1; float bv = float.NegativeInfinity;
            for (int i = 0; i < q.Length; i++)
            {
                int cell = i / 6;
                if (ok != null && !ok(cell)) continue;
                if (q[i] > bv) { bv = q[i]; best = cell; }
            }
            return best;
        }

        /// <summary>ε-greedy action from <paramref name="cell"/>; resamples until the move lands on an allowed cell. −1 if none can.</summary>
        public int SelectAction(int cell, System.Random rng, Func<int, bool> ok = null)
        {
            bool any = false;
            int greedy = -1; float gv = float.NegativeInfinity;
            for (int a = 0; a < 6; a++)
            {
                int to = grid.Move(cell, (WorkspaceGrid.Action)a);
                if (to < 0 || ok != null && !ok(to)) continue;
                any = true;
                if (q[cell * 6 + a] > gv) { gv = q[cell * 6 + a]; greedy = a; }
            }
            if (!any) return -1;
            if (P.paper) greedy = Argmax(cell);   // paper: greedy over the raw row, then resample invalid picks
            for (int tries = 0; tries < 1000; tries++)
            {
                int a = rng.NextDouble() < Epsilon ? rng.Next(6) : greedy;
                int to = grid.Move(cell, (WorkspaceGrid.Action)a);
                if (to >= 0 && (ok == null || ok(to))) return a;
            }
            // greedy target blocked by the mask: fall back to a random allowed move
            for (int a0 = rng.Next(6), k = 0; k < 6; k++)
            {
                int a = (a0 + k) % 6, to = grid.Move(cell, (WorkspaceGrid.Action)a);
                if (to >= 0 && (ok == null || ok(to))) return a;
            }
            return -1;
        }

        int Argmax(int cell)
        {
            int best = 0;
            for (int a = 1; a < 6; a++) if (q[cell * 6 + a] > q[cell * 6 + best]) best = a;
            return best;
        }

        /// <summary>Learn from the bubble shown after taking <paramref name="action"/> in <paramref name="cell"/>.</summary>
        public void Update(int cell, int action, int nextCell, float reward, Func<int, bool> ok = null)
        {
            int i = cell * 6 + action;
            float old = q[i];
            float td = reward + P.gamma * MaxQ(nextCell, P.paper ? null : ok) - old;
            q[i] = P.paper ? (1 - P.alpha) * old + P.alpha * td : old + P.alpha * td;
            Steps++;
            TotalReward += reward;
            if (P.paper)
            {
                float denom = Steps * TotalReward;
                Epsilon = denom == 0 ? 0.5f : Mathf.Max(Mathf.Min(PaperExplorationRate / denom, 0.5f), 0.3f);
            }
            else Epsilon = P.epsilon;
        }

        // ---------------------------------------------------------------- persistence (per subject)
        [Serializable]
        class Saved { public int nx, ny, nz; public bool paper; public float[] q; public int steps; public float totalReward, epsilon; }

        public string ToJson() => JsonUtility.ToJson(new Saved { nx = grid.nx, ny = grid.ny, nz = grid.nz, paper = P.paper, q = q, steps = Steps, totalReward = TotalReward, epsilon = Epsilon });

        public bool LoadJson(string json)
        {
            var s = JsonUtility.FromJson<Saved>(json);
            if (s == null || s.nx != grid.nx || s.ny != grid.ny || s.nz != grid.nz || s.q == null || s.q.Length != q.Length || s.paper != P.paper) return false;
            Array.Copy(s.q, q, q.Length);
            Steps = s.steps; TotalReward = s.totalReward; Epsilon = P.paper ? s.epsilon : P.epsilon;
            return true;
        }
    }
}
