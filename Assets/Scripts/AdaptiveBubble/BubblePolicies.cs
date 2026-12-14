using System;
using UnityEngine;

namespace Formosa.MR.AdaptiveBubble
{
    /// <summary>
    /// Where bubbles may appear. Therapist-forbidden cells are never used (also in paper mode). In product mode a cell
    /// that was missed <see cref="missesToCool"/> times in a row rests for <see cref="coolBubbles"/> bubbles.
    /// The mask never widens the range the therapist confirmed.
    /// </summary>
    public sealed class SafetyMask
    {
        public readonly bool[] allowed;
        readonly int[] misses, coolUntil;
        public int missesToCool = 3, coolBubbles = 10;
        public bool cooling = true;
        int clock;

        public SafetyMask(int cells)
        {
            allowed = new bool[cells]; misses = new int[cells]; coolUntil = new int[cells];
            for (int i = 0; i < cells; i++) allowed[i] = true;
        }

        // Side-specific views restrict placement while sharing the therapist's cooldown clock.
        readonly SafetyMask parent;
        public SafetyMask(SafetyMask parent) : this(parent.allowed.Length) { this.parent=parent; }
        public bool Ok(int cell) => cell >= 0 && cell < allowed.Length && allowed[cell] && (parent!=null ? parent.Ok(cell) : !cooling || clock >= coolUntil[cell]);
        public bool Cooling(int cell) => cooling && clock < coolUntil[cell];
        public int AllowedCount { get { int n = 0; foreach (var a in allowed) if (a) n++; return n; } }

        public void Report(int cell, BubbleOutcome o)
        {
            if (parent!=null) { parent.Report(cell,o); return; }
            clock++;
            if (!o.valid) return;
            if (o.popped) { misses[cell] = 0; return; }
            if (++misses[cell] >= missesToCool) { misses[cell] = 0; coolUntil[cell] = clock + coolBubbles; }
        }

        public void Tick() => clock++;

        public int RandomOk(System.Random rng)
        {
            int n = 0;
            for (int i = 0; i < allowed.Length; i++) if (Ok(i)) n++;
            if (n == 0) for (int i = 0; i < allowed.Length; i++) if (allowed[i]) n++;   // all cooling: use any allowed
            if (n == 0) return -1;
            int k = rng.Next(n);
            bool strict = false; for (int i = 0; i < allowed.Length; i++) if (Ok(i)) { strict = true; break; }
            for (int i = 0; i < allowed.Length; i++)
                if (strict ? Ok(i) : allowed[i]) { if (k == 0) return i; k--; }
            return -1;
        }
    }

    /// <summary>Picks the next bubble cell. All policies share the same game, visuals and scoring (study arms A/B/C).</summary>
    public interface IBubblePolicy
    {
        string Name { get; }
        int First(System.Random rng);
        /// <summary>The bubble in <paramref name="cell"/> ended with <paramref name="o"/>; returns the reward used (0 if none).</summary>
        float Report(int cell, BubbleOutcome o);
        int Next(System.Random rng);
        /// <summary>Therapist forced the next bubble: no learning on that transition.</summary>
        void Override(int cell);
    }

    /// <summary>A: fixed difficulty — uniform over the allowed range.</summary>
    public sealed class FixedPolicy : IBubblePolicy
    {
        readonly SafetyMask mask;
        public FixedPolicy(SafetyMask mask) { this.mask = mask; }
        public string Name => "fixed";
        public int First(System.Random rng) => mask.RandomOk(rng);
        public float Report(int cell, BubbleOutcome o) { mask.Report(cell, o); return 0; }
        public int Next(System.Random rng) => mask.RandomOk(rng);
        public void Override(int cell) { }
    }

    /// <summary>
    /// B: rule-based staircase on reach distance. Cell difficulty = normalised distance from the shoulder point
    /// (centre-x, mid-y, nearest depth). Easy pops raise the level, misses lower it, difficult pops hold it.
    /// </summary>
    public sealed class RulePolicy : IBubblePolicy
    {
        readonly WorkspaceGrid grid; readonly SafetyMask mask;
        public float Level { get; private set; } = 0.3f;
        public float easyStep = 0.05f, missStep = 0.08f, band = 0.12f, easyThreshold = 0.8f;
        public RulePolicy(WorkspaceGrid grid, SafetyMask mask) { this.grid = grid; this.mask = mask; }
        public string Name => "rule";

        public float Difficulty(int cell)
        {
            var c = grid.Coord(cell);
            var d = new Vector3((c.x + 0.5f) / grid.nx - 0.5f, (c.y + 0.5f) / grid.ny - 0.5f, (c.z + 0.5f) / grid.nz);
            return Mathf.Clamp01(d.magnitude / 1.2247f);   // corner of the unit box ≈ 1
        }

        public int First(System.Random rng) => Pick(rng);
        public int Next(System.Random rng) => Pick(rng);
        public void Override(int cell) { }

        public float Report(int cell, BubbleOutcome o)
        {
            mask.Report(cell, o);
            if (!o.valid) return 0;
            if (!o.popped) Level -= missStep;
            else if (o.K >= easyThreshold) Level += easyStep;
            Level = Mathf.Clamp01(Level);
            return 0;
        }

        int Pick(System.Random rng)
        {
            // cells whose difficulty is within the band around the level; widen until something qualifies
            for (float b = band; b <= 1.01f; b += 0.1f)
            {
                int n = 0;
                for (int i = 0; i < grid.Count; i++) if (mask.Ok(i) && Mathf.Abs(Difficulty(i) - Level) <= b) n++;
                if (n == 0) continue;
                int k = rng.Next(n);
                for (int i = 0; i < grid.Count; i++)
                    if (mask.Ok(i) && Mathf.Abs(Difficulty(i) - Level) <= b) { if (k == 0) return i; k--; }
            }
            return mask.RandomOk(rng);
        }
    }

    /// <summary>C: Q-learning (paper reproduction or product mode) restricted by the safety mask.</summary>
    public sealed class QPolicy : IBubblePolicy
    {
        public readonly QLearningAgent agent;
        public RewardPolicy reward;
        public bool learning = true;
        readonly SafetyMask mask;
        int current = -1, pendingFrom = -1, pendingAction = -1;

        public QPolicy(QLearningAgent agent, RewardPolicy reward, SafetyMask mask) { this.agent = agent; this.reward = reward; this.mask = mask; }
        public string Name => "q";
        bool Ok(int c) => mask.Ok(c);

        public int First(System.Random rng)
        {
            // paper: start of each day at the cell holding the largest Q; fresh table → random allowed cell
            int c = agent.Steps > 0 ? agent.BestStartCell(Ok) : -1;
            current = c >= 0 ? c : mask.RandomOk(rng);
            pendingFrom = pendingAction = -1;
            return current;
        }

        public float Report(int cell, BubbleOutcome o)
        {
            mask.Report(cell, o);
            if (!o.valid) { pendingFrom = -1; return 0; }   // tracking lost: never learn from it
            float r = reward.Reward(o);
            if (learning && pendingFrom >= 0 && cell == current) agent.Update(pendingFrom, pendingAction, cell, r, Ok);
            pendingFrom = -1;
            return r;
        }

        public int Next(System.Random rng)
        {
            int a = current >= 0 ? agent.SelectAction(current, rng, Ok) : -1;
            if (a < 0)
            {
                // boxed in by forbidden / resting cells: jump without a learning step
                current = mask.RandomOk(rng);
                pendingFrom = -1;
                return current;
            }
            pendingFrom = current; pendingAction = a;
            current = agent.grid.Move(current, (WorkspaceGrid.Action)a);
            return current;
        }

        public void Override(int cell) { current = cell; pendingFrom = -1; }
    }
}
