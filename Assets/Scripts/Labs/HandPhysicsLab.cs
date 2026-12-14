using System.Collections.Generic;
using UnityEngine;

namespace Formosa.MR.Labs
{
    /// <summary>
    /// Hand Physics Lab — finger/hand collisions and physical objects (plan: 手指碰撞、物件物理交互). Real rigid bodies sit
    /// on the table; push them with the open hand, or pick them up, and get each one into the green zone on the trained
    /// side. A block counts once it rests inside the zone, then a new one appears.
    /// mode: "" (push or carry) | "stack" (the zone needs a block on top of another).
    /// </summary>
    public sealed class HandPhysicsLab : Lab
    {
        public override string Kind => "physics";
        public override string Title => "推動與搬運";
        public const float Size = 0.05f, ZoneHalf = 0.075f, RestSpeed = 0.06f, RestSeconds = 0.4f;

        Vector3 zone;
        Transform zoneT;
        readonly List<Rigidbody> blocks = new List<Rigidbody>();
        readonly Dictionary<Rigidbody, float> rest = new Dictionary<Rigidbody, float>();
        int spawned;

        public Vector3 ZoneLocal => zone;
        public IReadOnlyList<Rigidbody> Blocks => blocks;

        protected override void Build()
        {
            zone = new Vector3(0.21f * SideSign, 0.001f, 0.06f);
            zoneT = Part(PrimitiveType.Cube, zone, new Vector3(ZoneHalf * 2, 0.002f, ZoneHalf * 2), Palette.Teal, true).transform;
            Fx.Ring(zoneT, true);
            Expose("zone", "綠色區域", Vector2.one * ZoneHalf * 2, () => zone, v => { zone = new Vector3(v.x, zone.y, v.z); zoneT.localPosition = zone; });
            for (int i = 0; i < 2; i++)
            {
                int k = i;
                Expose("cube", "方塊 " + (k + 1), Vector2.one * Size,
                    () => k < blocks.Count && blocks[k] ? L(blocks[k].position) : new Vector3(float.NaN,0,float.NaN),
                    v => { if (k < blocks.Count) Place(blocks[k], new Vector3(v.x, Size * .5f + .01f, v.z)); });
            }
        }

        protected override void Next()
        {
            while (blocks.Count < 2) Spawn();
            Step = "move";
            Say("把方塊推進或搬進綠色區域");
        }

        void Spawn()
        {
            var go = Fx.Make(PrimitiveType.Cube, root, Vector3.zero, Vector3.one * Size, Palette.Pieces[spawned++ % Palette.Pieces.Length], true);
            go.name = "Block";
            SoundingPart.Attach(go,PrimitiveType.Cube,SurfaceAudio.Sound.Wood);
            // away from the zone, on the other half of the table
            go.transform.localPosition = new Vector3(Rand(-0.2f, 0.02f) * SideSign, Size * 0.5f + 0.01f, Rand(-0.1f, 0.1f));
            go.transform.localRotation = Quaternion.Euler(0, Rand(0, 90), 0);
            var rb = go.AddComponent<Rigidbody>();
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            ctx.configureBody(rb);
            Fx.Shadow(go.transform, Size * 1.5f);
            blocks.Add(rb);
        }

        public bool InZone(Vector3 local) => Mathf.Abs(local.x - zone.x) < ZoneHalf && Mathf.Abs(local.z - zone.z) < ZoneHalf && local.y < (ctx.mode == "stack" ? 0.2f : 0.08f);

        protected override void Update(float dt)
        {
            Pulse(zoneT, new Vector3(ZoneHalf * 2, 0.002f, ZoneHalf * 2), 0.04f);
            float hx = ctx.tableSize.x * 0.5f + 0.2f;
            for (int i = blocks.Count - 1; i >= 0; i--)
            {
                var rb = blocks[i];
                if (!rb) { blocks.RemoveAt(i); continue; }
                var lp = L(rb.position);
                if (lp.y < -0.3f || Mathf.Abs(lp.x) > hx)   // fell off the table: put a fresh one back
                {
                    Misses++;
                    Fx.DestroyNow(rb.gameObject); blocks.RemoveAt(i); rest.Remove(rb);
                    continue;
                }
                bool ok = InZone(lp) && rb.linearVelocity.magnitude < RestSpeed && !rb.isKinematic && !ctx.isHeld(rb) && (ctx.mode != "stack" || lp.y > Size * 1.2f);
                rest.TryGetValue(rb, out var t);
                t = ok ? t + dt : 0;
                rest[rb] = t;
                if (t >= RestSeconds)
                {
                    var w = rb.position;
                    blocks.RemoveAt(i); rest.Remove(rb);
                    Fx.DestroyNow(rb.gameObject);
                    if (!Score(w, "block")) return;
                }
            }
            while (blocks.Count < 2) Spawn();
        }
    }
}
