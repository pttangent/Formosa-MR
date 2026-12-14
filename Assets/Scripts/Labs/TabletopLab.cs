using UnityEngine;

namespace Formosa.MR.Labs
{
    /// <summary>
    /// Tabletop Lab — real-table contact and sliding (plan: 實體桌面接觸與滑動). Trials alternate:
    ///   tap   — touch the disc on the table with a fingertip (or the palm); therapist-placed points are used in order
    ///   slide — keep a fingertip on the table and slide the puck along the dotted path into the ring
    /// mode: "" (both) | "tap" | "slide".
    /// </summary>
    public sealed class TabletopLab : Lab
    {
        public override string Kind => "tabletop";
        public override string Title => "桌面接觸與滑動";
        public const float TapRadius = 0.05f, ContactHeight = 0.022f, PalmHeight = 0.05f, SlideGrab = 0.05f, GoalRadius = 0.035f;

        Transform disc, halo, puck, goal;
        readonly Transform[] dots = new Transform[7];
        Vector3 discLocal, puckStart, goalLocal;
        bool sliding, slideTrial;
        int trial, targetIndex = -1;
        static readonly Vector3 DiscScale = new Vector3(0.08f, 0.003f, 0.08f), PuckScale = new Vector3(0.06f, 0.008f, 0.06f);

        public Vector3 DiscLocal => discLocal;
        public Vector3 PuckLocal => puck ? puck.localPosition : Vector3.zero;
        public Vector3 GoalLocal => goalLocal;
        public bool SlideTrial => slideTrial;

        protected override void Build()
        {
            disc = Part(PrimitiveType.Cylinder, Vector3.zero, DiscScale, Palette.Orange).transform;
            halo = Part(PrimitiveType.Cylinder, Vector3.zero, new Vector3(0.12f, 0.001f, 0.12f), Palette.Orange, true).transform;
            puck = Part(PrimitiveType.Cylinder, Vector3.zero, PuckScale, Palette.Orange).transform;
            goal = Part(PrimitiveType.Cylinder, Vector3.zero, new Vector3(0.09f, 0.002f, 0.09f), Palette.Teal, true).transform;
            puck.GetComponent<SoundingPart>().sliding=true;
            Fx.Ring(halo); Fx.Ring(goal);
            for (int i = 0; i < dots.Length; i++) dots[i] = Part(PrimitiveType.Sphere, Vector3.zero, Vector3.one * 0.012f, Palette.Cream).transform;
            Expose("target", "碰觸圓點", Vector2.one * .08f, () => disc.gameObject.activeSelf ? discLocal : new Vector3(float.NaN,0,float.NaN),
                v => { discLocal = new Vector3(v.x, discLocal.y, v.z); disc.localPosition = discLocal; halo.localPosition = discLocal + Vector3.up * 0.001f; });
            Expose("puck", "圓盤", Vector2.one * .06f, () => puck.gameObject.activeSelf ? puck.localPosition : new Vector3(float.NaN,0,float.NaN),
                v => { sliding = false; puck.localPosition = new Vector3(v.x, puck.localPosition.y, v.z); Dots(); });
            Expose("goal", "綠圈終點", Vector2.one * .1f, () => goal.gameObject.activeSelf ? goalLocal : new Vector3(float.NaN,0,float.NaN),
                v => { goalLocal = new Vector3(v.x, goalLocal.y, v.z); goal.localPosition = goalLocal; Dots(); });
        }

        void Dots()
        {
            for (int i = 0; i < dots.Length; i++) dots[i].localPosition = Vector3.Lerp(puck.localPosition, goalLocal, (i + 1f) / (dots.Length + 1f)) + Vector3.up * 0.003f;
        }

        protected override void Next()
        {
            slideTrial = ctx.mode == "slide" || ctx.mode != "tap" && trial % 2 == 1;
            trial++;
            sliding = false;
            disc.gameObject.SetActive(!slideTrial); halo.gameObject.SetActive(!slideTrial);
            puck.gameObject.SetActive(slideTrial); goal.gameObject.SetActive(slideTrial);
            foreach (var d in dots) d.gameObject.SetActive(slideTrial);
            if (!slideTrial)
            {
                if (ctx.targets.Count > 0)
                {
                    targetIndex = ctx.targetOrder == "random" && ctx.targets.Count > 1 ? (targetIndex + 1 + rng.Next(ctx.targets.Count - 1)) % ctx.targets.Count : (targetIndex + 1) % ctx.targets.Count;
                    var p = ctx.targets[targetIndex];
                    discLocal = new Vector3(p.x, DiscScale.y, p.y);
                }
                else discLocal = new Vector3(Rand(-0.22f, 0.22f), DiscScale.y, Rand(-0.1f, 0.15f));
                disc.localPosition = discLocal; halo.localPosition = discLocal + Vector3.up * 0.001f;
                Say("用手指碰觸桌上的橘色圓點");
                Step = "tap";
            }
            else
            {
                // across the body toward the trained side, 18–30 cm
                float s = SideSign;
                puckStart = new Vector3(Rand(-0.18f, -0.05f) * s, PuckScale.y, Rand(-0.1f, 0.0f));
                goalLocal = puckStart + new Vector3(Rand(0.18f, 0.3f) * s, 0, Rand(0.02f, 0.14f));
                goalLocal.x = Mathf.Clamp(goalLocal.x, -0.3f, 0.3f); goalLocal.z = Mathf.Clamp(goalLocal.z, -0.12f, 0.2f); goalLocal.y = 0.002f;
                puck.localPosition = puckStart; goal.localPosition = goalLocal;
                for (int i = 0; i < dots.Length; i++) dots[i].localPosition = Vector3.Lerp(puckStart, goalLocal, (i + 1f) / (dots.Length + 1f)) + Vector3.up * 0.003f;
                Say("按住圓盤，推進綠圈");
                Step = "slide";
            }
        }

        protected override void Update(float dt)
        {
            if (!slideTrial)
            {
                float near = 1f;
                foreach (var h in Hands())
                {
                    var tip = L(h.indexTip); var palm = L(h.palm);
                    near = Mathf.Min(near, FlatDist(tip, discLocal));
                    bool tipHit = FlatDist(tip, discLocal) < TapRadius && tip.y < ContactHeight;
                    bool palmHit = FlatDist(palm, discLocal) < TapRadius && palm.y < PalmHeight;
                    if (tipHit || palmHit) { if (Score(W(discLocal), "tap")) Next(); return; }
                }
                // hover: the halo grows and brightens as the hand comes close
                float k = Mathf.Clamp01(1f - near / 0.2f);
                halo.localScale = new Vector3(0.12f + 0.06f * k, 0.001f, 0.12f + 0.06f * k);
                Pulse(disc, DiscScale, 0.06f + 0.1f * k);
                disc.localPosition = discLocal + Vector3.up * (disc.localScale.y - DiscScale.y);
                return;
            }
            bool touching = false;
            foreach (var h in Hands())
            {
                var tip = L(h.indexTip);
                var p = puck.localPosition;
                if (tip.y < ContactHeight + 0.01f && FlatDist(tip, p) < (sliding ? SlideGrab * 1.6f : SlideGrab))
                {
                    touching = true;
                    if (!sliding) Fx.Click(puck.position);
                    var to = new Vector3(tip.x, p.y, tip.z);
                    puck.localPosition = Vector3.Lerp(p, to, 1f - Mathf.Exp(-dt * 25f));
                    break;
                }
            }
            sliding = touching;
            Fx.Tint(puck.GetComponent<Renderer>(), sliding ? Palette.Red : Palette.Orange);
            if (FlatDist(puck.localPosition, goalLocal) < GoalRadius) { if (Score(W(goalLocal), "slide")) Next(); }
        }
    }
}
