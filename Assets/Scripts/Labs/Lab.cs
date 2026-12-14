using System;
using System.Collections.Generic;
using Formosa.MR.HandPhysics;
using Formosa.MR.HandTracking;
using UnityEngine;

namespace Formosa.MR.Labs
{
    /// <summary>What a level gets from the scene. Positions are table-local metres (x right, y up, z away from the patient).</summary>
    public sealed class LabContext
    {
        public Transform table;
        public Vector2 tableSize = new Vector2(0.9f, 0.6f);
        public IHandSource hands;
        public GrabParams grab = new GrabParams();
        public List<Vector2> targets = new List<Vector2>();   // therapist-placed points (Tabletop Lab taps)
        public string targetOrder = "sequence";
        public Func<bool> postureOk = () => true;              // trunk monitor in strict mode
        public Action<string, float> say = (t, s) => { };      // patient instruction
        public Action<Rigidbody> configureBody = rb => { };    // physics settings from the therapist
        public Func<Rigidbody, bool> isHeld = rb => false;     // a hand is holding it (HandGrabber)
        public string side = "right";                          // affected / trained side
        public string mode = "";                               // level-specific variant
        public EquipmentSettings equipment = new EquipmentSettings();   // equipment sandbox difficulty
        public int seed = Environment.TickCount;
        public Func<int, bool> handBusy = i => false;           // that hand already holds a free object
    }

    /// <summary>A piece of a level the therapist can see on the map and drag (table-local x/z, footprint in m).</summary>
    public sealed class LabItem
    {
        public int id;
        public string kind, label;
        public Vector2 size;
        public Func<Vector3> get;
        public Action<Vector3> set;
    }

    /// <summary>
    /// One training level on the calibrated table. Levels build their own objects under a root parented to the table,
    /// read hands every frame and call Score() on each success. Pausing hides the root (physics freezes with it).
    /// </summary>
    public abstract class Lab
    {
        public abstract string Kind { get; }     // protocol taskKind
        public abstract string Title { get; }    // shown to patient and therapist
        public string State { get; private set; } = "idle";   // idle | running | paused
        public int Successes { get; private set; }
        public int Misses { get; protected set; }
        public int Goal { get; private set; } = 12;
        public float Seconds { get; private set; }
        public string Step { get; protected set; } = "";       // current sub-task, e.g. "button"
        public string Prompt { get; protected set; } = "";     // current instruction
        public event Action<Lab, string, Vector3> Scored;
        public event Action<Lab> Finished;

        protected LabContext ctx;
        readonly List<LabItem> items = new List<LabItem>();
        public IReadOnlyList<LabItem> Items => items;
        protected Transform root;
        protected System.Random rng;

        public void Begin(LabContext c, int goal = 12)
        {
            End();
            ctx = c; rng = new System.Random(c.seed);
            Goal = Mathf.Clamp(goal, 1, 200); Successes = 0; Misses = 0; Seconds = 0;
            root = new GameObject(Kind + "Lab").transform;
            root.SetParent(c.table, false);
            State = "running";
            items.Clear();
            Build();
            Next();
        }

        public void Tick(float dt)
        {
            if (State != "running" || !root) return;
            Seconds += dt;
            Update(dt);
        }

        public virtual void Pause() { if (State != "running") return; State = "paused"; if (root) root.gameObject.SetActive(false); }
        public void Resume() { if (State != "paused") return; State = "running"; if (root) root.gameObject.SetActive(true); }

        public virtual void End()
        {
            if (State == "idle" && !root) return;
            State = "idle";
            if (root) Fx.DestroyNow(root.gameObject);
            root = null;
        }

        protected abstract void Build();
        protected abstract void Next();
        protected abstract void Update(float dt);

        protected void Say(string text, float seconds = 0) { Prompt = text; ctx.say(text, seconds); }

        /// <returns>false when the set is complete (the level has ended).</returns>
        protected bool Score(Vector3 world, string what)
        {
            if (!ctx.postureOk())
            {
                Misses++;
                Fx.Fail(world);
                ctx.say("身體坐正，用手臂伸過去", 3);
                return true;
            }
            Successes++;
            Fx.Success(world, Palette.Teal);
            Scored?.Invoke(this, what, world);
            if (Successes >= Goal)
            {
                ctx.say($"完成！{Title} 共 {Successes} 次", 6);
                End();
                Finished?.Invoke(this);
                return false;
            }
            return true;
        }

        // Sandbox metrics never issue commands, advance a level or remove an object.
        protected void RecordMotion(Vector3 at)
        {
            if (!ctx.postureOk()) { Misses++; return; }
            Successes++;
            Scored?.Invoke(this,Step,at);
        }

        // ------------------------------------------------------------ therapist placement

        /// <summary>Show a piece on the therapist's map. get/set work in table-local metres.</summary>
        protected void Expose(string kind, string label, Vector2 size, Func<Vector3> get, Action<Vector3> set)
            => items.Add(new LabItem { id = items.Count + 1, kind = kind, label = label, size = size, get = get, set = set });

        /// <summary>Move a piece to table-local x/z (kept on the table, height unchanged).</summary>
        public virtual bool MoveItem(int id, float x, float z)
        {
            var item = items.Find(i => i.id == id);
            if (item == null || State == "idle" || !root) return false;
            float hx = Mathf.Max(0, ctx.tableSize.x * .5f - item.size.x * .5f), hz = Mathf.Max(0, ctx.tableSize.y * .5f - item.size.y * .5f);
            var at = item.get();
            item.set(new Vector3(Mathf.Clamp(x, -hx, hx), at.y, Mathf.Clamp(z, -hz, hz)));
            return true;
        }

        /// <summary>Moves the level's own children whose position lies in a table-local rectangle.</summary>
        protected void ShiftChildren(Vector3 centre, Vector2 half, Vector3 delta, params Transform[] skip)
        {
            if (!root) return;
            foreach (Transform c in root)
            {
                if (Array.IndexOf(skip, c) >= 0) continue;
                var p = c.localPosition;
                if (Mathf.Abs(p.x - centre.x) <= half.x && Mathf.Abs(p.z - centre.z) <= half.y) c.localPosition = p + delta;
            }
        }

        /// <summary>Teleports a loose body (table-local position), dropping its motion.</summary>
        protected void Place(Rigidbody rb, Vector3 local)
        {
            if (!rb) return;
            var w = W(local);
            rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero;
            rb.position = w; rb.transform.position = w;
        }

        // ------------------------------------------------------------ helpers
        protected Vector3 W(Vector3 local) => ctx.table.TransformPoint(local);
        protected Vector3 L(Vector3 world) => ctx.table.InverseTransformPoint(world);
        protected float Rand(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        protected float SideSign => ctx.side == "left" ? -1f : 1f;

        protected IEnumerable<HandSample> Hands()
        {
            if (ctx.hands == null) yield break;
            for (int i = 0; i < 2; i++) if (ctx.hands.TryGetHand((Side)i, out var h)) yield return h;
        }

        protected static float FlatDist(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

        protected GameObject Part(PrimitiveType t, Vector3 local, Vector3 scale, Color c, bool glow = false)
        {
            var go=Fx.Make(t,root,local,scale,c,false,glow);
            // Ignore graphic ticks, halos, route markers and socket inlays.
            if (!glow && Mathf.Max(scale.x,scale.z)>.024f && scale.y>.002f)
                SoundingPart.Attach(go,t,Kind=="mechanical" ? SurfaceAudio.Sound.Metal :
                    Kind=="assembly" ? SurfaceAudio.Sound.Wood : SurfaceAudio.Sound.Polymer);
            return go;
        }

        /// <summary>Gentle breathing scale for the thing the patient should act on next.</summary>
        protected static void Pulse(Transform t, Vector3 baseScale, float amount = 0.08f)
        {
            if (t) t.localScale = baseScale * (1f + amount * (0.5f + 0.5f * Mathf.Sin(Time.time * 5f)));
        }
    }

    public static class LabCatalog
    {
        public static readonly string[] Kinds = { "physics", "mechanical", "assembly", "tabletop", "equipment" };
        public static bool IsLab(string kind) => Array.IndexOf(Kinds, kind) >= 0;

        public static Lab Create(string kind)
        {
            switch (kind)
            {
                case "physics": return new HandPhysicsLab();
                case "mechanical": return new MechanicalLab();
                case "assembly": return new AssemblyLab();
                case "tabletop": return new TabletopLab();
                case "equipment": return new EquipmentLab();
                default: return null;
            }
        }
    }
}
