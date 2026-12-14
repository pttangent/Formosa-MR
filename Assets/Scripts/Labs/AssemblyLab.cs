using UnityEngine;

namespace Formosa.MR.Labs
{
    /// <summary>
    /// Assembly Lab — grasp, pinch, place, assemble (plan: 抓握、捏取、放置及組裝). Coloured pegs stand on the table;
    /// pinch (or grip) one, carry it and let go over the hole of the same colour on the board. A wrong hole bounces
    /// the peg back down beside it. When the board is full it clears and a new round starts.
    /// mode: "" (colour matching) | "any" (any hole).
    /// </summary>
    public sealed class AssemblyLab : Lab
    {
        public override string Kind => "assembly";
        public override string Title => "捏取與組裝";
        public const int Count = 3;
        public const float PegH = 0.07f, PegD = 0.032f, PickReach = 0.045f, SnapRadius = 0.035f, BoardTop = 0.03f;

        sealed class Peg { public Transform t; public int color; public bool placed; public int hole = -1; }
        readonly Peg[] pegs = new Peg[Count];
        readonly Vector3[] holes = new Vector3[Count];
        readonly int[] holeColor = new int[Count];
        readonly int[] heldBy = { -1, -1 };   // per hand: peg index
        float resetAt = -1;

        public Vector3 HoleLocal(int i) => holes[i];
        public int HoleColor(int i) => holeColor[i];
        public Vector3 PegLocal(int i) => pegs[i].t.localPosition;
        public int PegColor(int i) => pegs[i].color;
        public bool PegPlaced(int i) => pegs[i].placed;
        public int Held(int hand) => heldBy[hand];

        protected override void Build()
        {
            var boardAt = new Vector3(0.04f * SideSign, BoardTop * 0.5f, 0.13f);
            Part(PrimitiveType.Cube, boardAt, new Vector3(0.32f, BoardTop, 0.1f), Palette.Sand);
            for (int i = 0; i < Count; i++)
            {
                holes[i] = new Vector3(boardAt.x + (i - 1) * 0.1f, BoardTop, boardAt.z);
                holeColor[i] = i;
                Part(PrimitiveType.Cylinder, holes[i] + Vector3.up * 0.001f, new Vector3(0.05f, 0.001f, 0.05f), Palette.Pieces[i], true);
                Part(PrimitiveType.Cylinder, holes[i] + Vector3.up * 0.0015f, new Vector3(PegD + 0.004f, 0.001f, PegD + 0.004f), Palette.Ink);
                pegs[i] = new Peg { t = Part(PrimitiveType.Cylinder, Vector3.zero, new Vector3(PegD, PegH * 0.5f, PegD), Palette.Pieces[i]).transform, color = i };
                Fx.Shadow(pegs[i].t, PegD * 1.4f);
            }
        }

        protected override void Next()
        {
            // new round: shuffle peg spots in front of the board
            var spots = new[] { -0.13f, 0f, 0.13f };
            for (int i = spots.Length - 1; i > 0; i--) { int j = rng.Next(i + 1); var t = spots[i]; spots[i] = spots[j]; spots[j] = t; }
            for (int i = 0; i < Count; i++)
            {
                var p = pegs[i];
                p.placed = false; p.hole = -1;
                p.t.localPosition = new Vector3(spots[i], PegH * 0.5f, Rand(-0.1f, -0.05f));
            }
            heldBy[0] = heldBy[1] = -1;
            resetAt = -1;
            Step = "place";
            Say(ctx.mode == "any" ? "捏起小柱子，放進板子上的洞" : "捏起小柱子，放進同顏色的洞");
        }

        protected override void Update(float dt)
        {
            if (resetAt > 0) { if (Seconds >= resetAt) Next(); return; }
            for (int hi = 0; hi < 2; hi++)
            {
                if (ctx.hands == null || !ctx.hands.TryGetHand((HandTracking.Side)hi, out var h)) { Drop(hi); continue; }
                bool pinching = h.pinch >= ctx.grab.EffectivePinch, gripping = h.grip >= ctx.grab.EffectiveGrip;
                bool released = h.pinch < ctx.grab.EffectivePinch * ctx.grab.releaseRatio && h.grip < ctx.grab.EffectiveGrip * ctx.grab.releaseRatio;
                var at = L(pinching || !gripping ? h.pinchPoint : h.palm);
                if (heldBy[hi] < 0)
                {
                    if (!pinching && !gripping) continue;
                    int best = -1; float bd = PickReach * (ctx.grab.assist ? 2f : 1f);
                    for (int i = 0; i < Count; i++)
                    {
                        if (pegs[i].placed || heldBy[0] == i || heldBy[1] == i) continue;
                        float d = Vector3.Distance(at, pegs[i].t.localPosition);
                        if (d < bd) { bd = d; best = i; }
                    }
                    if (best >= 0) { heldBy[hi] = best; Fx.Click(pegs[best].t.position); }
                }
                else if (released) Release(hi);
                else pegs[heldBy[hi]].t.localPosition = new Vector3(at.x, Mathf.Max(at.y, PegH * 0.5f), at.z);
            }
        }

        void Drop(int hi) { if (heldBy[hi] >= 0) Release(hi); }

        void Release(int hi)
        {
            var p = pegs[heldBy[hi]];
            heldBy[hi] = -1;
            var pos = p.t.localPosition;
            for (int i = 0; i < Count; i++)
            {
                if (FlatDist(pos, holes[i]) > SnapRadius) continue;
                bool taken = false; foreach (var q in pegs) if (q.placed && q.hole == i) taken = true;
                if (taken) break;
                if (ctx.mode != "any" && holeColor[i] != p.color)
                {
                    Fx.Fail(p.t.position);
                    p.t.localPosition = new Vector3(holes[i].x, PegH * 0.5f, holes[i].z - 0.09f);
                    Misses++;
                    return;
                }
                p.placed = true; p.hole = i;
                p.t.localPosition = holes[i] + Vector3.up * (PegH * 0.5f - 0.02f);   // sunk 2 cm into the board
                if (!Score(p.t.position, "peg")) return;
                bool full = true; foreach (var q in pegs) full &= q.placed;
                if (full) { resetAt = Seconds + 1.2f; Say("全部放好了！", 1.2f); }
                return;
            }
            // not over a hole: stand it up on the table where it was let go (inside the table)
            float hx = ctx.tableSize.x * 0.5f - 0.03f, hz = ctx.tableSize.y * 0.5f - 0.03f;
            p.t.localPosition = new Vector3(Mathf.Clamp(pos.x, -hx, hx), PegH * 0.5f, Mathf.Clamp(pos.z, -hz, hz));
            Fx.Soft(p.t.position);
        }
    }
}
