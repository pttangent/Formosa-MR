using System;
using System.IO;
using Formosa.MR.HandTracking;
using UnityEngine;

namespace Formosa.MR.AdaptiveBubble
{
    /// <summary>
    /// Adaptive Bubble Lab: one bubble at a time in the calibrated workspace; the patient reaches and touches it with the
    /// chosen hand. Each reach is scored (m1–m4 → K), turned into a reward and fed to the selected policy, which places
    /// the next bubble. Runs inside the MR Rehabilitation Scene on the calibrated table frame.
    /// </summary>
    public sealed class BubbleGame : MonoBehaviour
    {
        public Transform table;                  // table anchor (workspace frame)
        public Material bubbleMaterial;
        public Material popMaterial;
        public IHandSource Hands { get; set; }
        public MovementQuality.Reference reference = new MovementQuality.Reference();

        public BubbleSettings Settings { get; private set; } = new BubbleSettings();
        public WorkspaceGrid Grid { get; private set; }
        public SafetyMask Mask { get; private set; }
        public IBubblePolicy Policy { get; private set; }
        public QLearningAgent Agent { get; private set; }
        public string State { get; private set; } = "idle";   // idle | running | paused
        public int Done { get; private set; }
        public int Popped { get; private set; }
        public int Current { get; private set; } = -1;
        public float Elapsed { get; private set; }
        public float LastK { get; private set; }
        public float LastReward { get; private set; }
        public string LastResult { get; private set; } = "";   // pop | miss | invalid

        // per-cell statistics for the heatmap (this set)
        public int[] Shows, Pops; public float[] SumK;

        /// <summary>(cell, outcome, kinematics, reward) after every bubble — the session log writes these.</summary>
        public event Action<int, BubbleOutcome, MovementQuality.Result, float> BubbleEnded;
        public event Action Finished;

        /// <summary>Where this subject's Q-table lives (set when the subject is entered); null = don't persist.</summary>
        public string QTableDirectory;
        public string SubjectId = "";

        GameObject bubble;
        ParticleSystem popFx;
        AudioSource audioSrc;
        readonly MovementQuality[] mq = { new MovementQuality(), new MovementQuality() };
        float bubbleAge, gap;
        System.Random rng = new System.Random();
        int forcedNext = -1;

        void Awake() => Configure(Settings);

        public BubbleSettings Configure(BubbleSettings s)
        {
            if (State != "idle") Stop();
            var old = Settings;
            Settings = s.Clamped();
            bool regrid = Grid == null || old.layout != Settings.layout || old.grid != Settings.grid;
            if (regrid)
            {
                Grid = Settings.MakeGrid();
                Mask = new SafetyMask(Grid.Count);
                Shows = new int[Grid.Count]; Pops = new int[Grid.Count]; SumK = new float[Grid.Count];
                Agent = null;
            }
            Mask.cooling = Settings.reward == "safe";
            BuildPolicy();
            return Settings;
        }

        void BuildPolicy()
        {
            bool paper = Settings.reward == "paper" && Settings.grid == "paper";
            var p = paper ? QLearningAgent.Params.Paper() : QLearningAgent.Params.Product(Settings.epsilon);
            if (Agent == null || Agent.P.paper != p.paper) { Agent = new QLearningAgent(Grid, p); LoadQ(); }
            else Agent.P = p;
            if (Settings.policy == "fixed") Policy = new FixedPolicy(Mask);
            else if (Settings.policy == "rule") Policy = new RulePolicy(Grid, Mask);
            else Policy = new QPolicy(Agent, Settings.reward == "paper" ? RewardPolicy.Paper() : RewardPolicy.Safe(), Mask) { learning = Settings.learning };
        }

        /// <summary>Therapist-forbidden cells (indices). Never widens anything already forbidden by layout.</summary>
        public void SetForbidden(int[] cells)
        {
            for (int i = 0; i < Mask.allowed.Length; i++) Mask.allowed[i] = true;
            if (cells != null) foreach (var c in cells) if (c >= 0 && c < Mask.allowed.Length) Mask.allowed[c] = false;
            if (Current >= 0 && !Mask.allowed[Current] && State == "running") { HideBubble(); gap = 0.3f; }
        }

        public bool ForceNext(int cell)
        {
            if (cell < 0 || cell >= Grid.Count || !Mask.allowed[cell]) return false;
            forcedNext = cell;
            return true;
        }

        public void ResetQ()
        {
            Agent?.Reset();
            SaveQ();
        }

        // ------------------------------------------------------------ set lifecycle
        public bool StartSet()
        {
            if (Mask.AllowedCount == 0) return false;
            Done = Popped = 0; Elapsed = 0; LastResult = "";
            Array.Clear(Shows, 0, Shows.Length); Array.Clear(Pops, 0, Pops.Length); Array.Clear(SumK, 0, SumK.Length);
            State = "running";
            Current = forcedNext >= 0 ? forcedNext : Policy.First(rng);
            if (forcedNext >= 0) { Policy.Override(forcedNext); forcedNext = -1; }
            Spawn(Current);
            return true;
        }

        public void Pause() { if (State != "running") return; State = "paused"; HideBubble(); }

        public void Resume()
        {
            if (State != "paused") return;
            State = "running";
            if (Current >= 0) Spawn(Current);   // same bubble, fresh timer (the pause was not the patient's miss)
        }

        public void Stop()
        {
            if (State == "idle") return;
            State = "idle";
            HideBubble();
            SaveQ();
        }

        void Update()
        {
            if (State != "running") return;
            Advance(Time.deltaTime);
        }

        /// <summary>One game step (Update; tests call it with an explicit dt).</summary>
        public void Advance(float dt)
        {
            if (State != "running") return;
            Elapsed += dt;
            if (bubble == null)
            {
                if ((gap -= dt) > 0) return;
                NextBubble();
                return;
            }
            bubbleAge += dt;
            var centre = bubble.transform.position;
            float r = Settings.diameter * 0.5f;
            for (int i = 0; i < 2; i++)
            {
                if (!UsesHand(i)) { continue; }
                Vector3? p = null;
                if (Hands != null && Hands.TryGetHand((Side)i, out var h))
                {
                    p = h.pinchPoint;
                    // touch: fingertips or palm inside the bubble (plus a 1.5 cm skin margin)
                    if ((h.pinchPoint - centre).magnitude <= r + 0.015f || (h.palm - centre).magnitude <= r + 0.015f)
                    {
                        mq[i].Add(bubbleAge, p);
                        End(true, i);
                        return;
                    }
                }
                mq[i].Add(bubbleAge, p);
            }
            if (bubbleAge >= Settings.lifetime) End(false, NearestHand(centre));
        }

        bool UsesHand(int i) => Settings.hand == "both" || (i == 0 ? Settings.hand == "left" : Settings.hand == "right");

        int NearestHand(Vector3 c)
        {
            int best = Settings.hand == "left" ? 0 : 1; float bd = float.MaxValue;
            for (int i = 0; i < 2; i++)
                if (UsesHand(i) && Hands != null && Hands.TryGetHand((Side)i, out var h) && (h.pinchPoint - c).sqrMagnitude < bd) { bd = (h.pinchPoint - c).sqrMagnitude; best = i; }
            return best;
        }

        void End(bool popped, int hand)
        {
            var res = mq[hand].Finish(bubbleAge, reference);
            BubbleOutcome o;
            if (popped) o = res.valid ? BubbleOutcome.Pop(res.K) : new BubbleOutcome { popped = true, valid = false, K = 0 };
            else o = res.valid ? BubbleOutcome.Miss() : BubbleOutcome.Invalid();   // lost tracking is not the patient's miss
            int cell = Current;
            Shows[cell]++;
            if (popped) { Pops[cell]++; Popped++; if (res.valid) SumK[cell] += res.K; PopFx(bubble.transform.position); }
            LastK = o.popped ? o.K : 0;
            LastReward = Policy.Report(cell, o);
            LastResult = !o.valid ? "invalid" : popped ? "pop" : "miss";
            HideBubble();
            Done++;
            BubbleEnded?.Invoke(cell, o, res, LastReward);
            if (Done >= Settings.count)
            {
                Stop();
                Finished?.Invoke();
                return;
            }
            gap = 0.6f;
        }

        void NextBubble()
        {
            if (forcedNext >= 0) { Current = forcedNext; Policy.Override(forcedNext); forcedNext = -1; }
            else Current = Policy.Next(rng);
            if (Current < 0) { Stop(); return; }
            Spawn(Current);
        }

        // ------------------------------------------------------------ geometry
        /// <summary>Workspace box (table-local min corner and size) for the current layout.</summary>
        public void Box(out Vector3 min, out Vector3 size)
        {
            var s = Settings;
            float r = s.diameter * 0.5f;
            switch (s.layout)
            {
                case "table":   // bubbles resting just above the table top
                    min = new Vector3(-s.width / 2, r + 0.01f, s.near); size = new Vector3(s.width, 0, s.depth); break;
                case "wall":    // a vertical sheet half-way into the workspace
                    min = new Vector3(-s.width / 2, s.baseHeight, s.near + s.depth * 0.5f); size = new Vector3(s.width, s.height, 0); break;
                default:
                    min = new Vector3(-s.width / 2, s.baseHeight, s.near); size = new Vector3(s.width, s.height, s.depth); break;
            }
        }

        public Vector3 CellWorld(int cell)
        {
            Box(out var min, out var size);
            var local = Grid.Centre(cell, min, size);
            return table ? table.TransformPoint(local) : local;
        }

        void Spawn(int cell)
        {
            HideBubble();
            bubble = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            bubble.name = "Bubble";
            var col = bubble.GetComponent<Collider>();
            if (Application.isPlaying) Destroy(col); else DestroyImmediate(col);
            if (bubbleMaterial) bubble.GetComponent<Renderer>().sharedMaterial = bubbleMaterial;
            bubble.transform.SetParent(transform, false);
            bubble.transform.position = CellWorld(cell);
            bubble.transform.localScale = Vector3.one * Settings.diameter;
            bubbleAge = 0;
            var c = bubble.transform.position;
            for (int i = 0; i < 2; i++) mq[i].Begin(c);
        }

        void HideBubble()
        {
            if (!bubble) return;
            if (Application.isPlaying) Destroy(bubble); else DestroyImmediate(bubble);
            bubble = null;
        }

        public Vector3? BubblePosition => bubble ? bubble.transform.position : (Vector3?)null;

        void PopFx(Vector3 at)
        {
            if (!Application.isPlaying) return;
            if (popFx == null)
            {
                var go = new GameObject("BubblePopFx");
                go.transform.SetParent(transform, false);
                popFx = go.AddComponent<ParticleSystem>();
                popFx.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = popFx.main; main.playOnAwake = false; main.loop = false; main.startLifetime = 0.45f; main.startSpeed = 0.6f;
                main.startSize = 0.012f; main.duration = 0.2f; main.gravityModifier = 0.2f; main.startColor = new Color(0.75f, 0.95f, 1f, 0.9f);
                var em = popFx.emission; em.rateOverTime = 0;
                var sh = popFx.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 0.03f;
                if (popMaterial) go.GetComponent<ParticleSystemRenderer>().sharedMaterial = popMaterial;
                audioSrc = go.AddComponent<AudioSource>();
                audioSrc.spatialBlend = 1f; audioSrc.playOnAwake = false;
                audioSrc.clip = PopClip();
            }
            popFx.transform.position = at;
            popFx.Emit(40);
            audioSrc.transform.position = at;
            audioSrc.pitch = 0.9f + (float)rng.NextDouble() * 0.3f;
            audioSrc.Play();
        }

        /// <summary>Short synthesized "pop": a 60 ms noise burst with a fast decay and a falling tone.</summary>
        static AudioClip PopClip()
        {
            const int rate = 44100; int n = rate * 60 / 1000;
            var data = new float[n]; var r = new System.Random(7);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate, env = Mathf.Exp(-t * 70f);
                data[i] = env * (0.6f * (float)(r.NextDouble() * 2 - 1) + 0.5f * Mathf.Sin(2 * Mathf.PI * (900f - 6000f * t) * t));
            }
            var clip = AudioClip.Create("pop", n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        // ------------------------------------------------------------ Q-table persistence
        string QPath => string.IsNullOrEmpty(QTableDirectory) || string.IsNullOrEmpty(SubjectId) ? null
            : Path.Combine(QTableDirectory, $"{SubjectId}_{Settings.layout}_{Settings.grid}_{(Agent != null && Agent.P.paper ? "paper" : "product")}.json");

        public void SaveQ()
        {
            var p = QPath; if (p == null || Agent == null) return;
            try { Directory.CreateDirectory(QTableDirectory); File.WriteAllText(p, Agent.ToJson()); } catch (Exception e) { Debug.LogWarning($"[BubbleGame] save Q: {e.Message}"); }
        }

        public void LoadQ()
        {
            var p = QPath; if (p == null || Agent == null || !File.Exists(p)) return;
            try { Agent.LoadJson(File.ReadAllText(p)); } catch (Exception e) { Debug.LogWarning($"[BubbleGame] load Q: {e.Message}"); }
        }

        /// <summary>Called when the therapist enters a subject: each subject keeps their own learned map.</summary>
        public void SetSubject(string id, string directory)
        {
            if (State != "idle") Stop();
            SubjectId = id ?? ""; QTableDirectory = directory;
            Agent = null;
            BuildPolicy();
        }
    }
}
