using System;
using System.IO;
using Formosa.MR.HandTracking;
using UnityEngine;

namespace Formosa.MR.AdaptiveBubble
{
    /// <summary>
    /// Adaptive Bubble Lab: one bubble per selected hand in the calibrated workspace; the patient reaches and touches it with the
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
        public int Current => cells[0]>=0 ? cells[0] : cells[1];
        public int LeftCell => cells[0];
        public int RightCell => cells[1];
        public int LeftPops { get; private set; }
        public int RightPops { get; private set; }
        public string LastHand { get; private set; }
        public bool Both => Settings.hand=="both";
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

        readonly int[] cells = {-1,-1};
        readonly GameObject[] targets = new GameObject[2];
        readonly ParticleSystem[] bursts = new ParticleSystem[2];
        readonly AudioSource[] sounds = new AudioSource[2];
        readonly MovementQuality[] mq = { new MovementQuality(), new MovementQuality() };
        readonly SafetyMask[] lanes = new SafetyMask[2];
        readonly IBubblePolicy[] policies = new IBubblePolicy[2];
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
            for (int i=0;i<2;i++)
            {
                var mask = lanes[i] = Both ? new SafetyMask(Mask) : Mask;
                policies[i] = Settings.policy switch {
                    "fixed" => new FixedPolicy(mask),
                    "rule" => new RulePolicy(Grid,mask),
                    _ => new QPolicy(Agent,Settings.reward=="paper" ? RewardPolicy.Paper() : RewardPolicy.Safe(),mask) { learning=Settings.learning }
                };
            }
            Policy = policies[Settings.hand=="right" ? 1 : 0];
            RefreshLanes();
        }

        bool UsesHand(int i) => Both || Settings.hand==(i==0 ? "left" : "right");

        void RefreshLanes()
        {
            if (Both)
                for(int cell=0;cell<Grid.Count;cell++)
                {
                    float x=LaneX(cell)-Settings.midlineOffset;
                    float clearance=Settings.diameter*.5f+.008f;
                    lanes[0].allowed[cell]=Mask.allowed[cell] && x<=-clearance;
                    lanes[1].allowed[cell]=Mask.allowed[cell] && x>=clearance;
                }
            if (forcedNext>=0 && !CanPlace(forcedNext)) forcedNext=-1;
        }

        bool CanPlace(int cell) => cell>=0 && cell<Grid.Count &&
            (lanes[0].allowed[cell] || lanes[1].allowed[cell]);
        public bool CanStart => lanes[0].AllowedCount>0 && lanes[1].AllowedCount>0;

        /// <summary>Therapist-forbidden cells (indices). Never widens anything already forbidden by layout.</summary>
        public void SetForbidden(int[] excluded)
        {
            for (int i = 0; i < Mask.allowed.Length; i++) Mask.allowed[i] = true;
            if (excluded != null) foreach (var c in excluded) if (c >= 0 && c < Mask.allowed.Length) Mask.allowed[c] = false;
            RefreshLanes();
            if (State=="idle") return;
            if (!CanStart) { Stop(); return; }
            for(int i=0;i<2;i++)
                if (cells[i]>=0 && !lanes[i].allowed[cells[i]])
                {
                    Hide(i);
                    cells[i]=lanes[i].RandomOk(rng);
                    policies[i].Override(cells[i]);
                    if(State=="running") Spawn(i);
                }
        }

        public bool ForceNext(int cell)
        {
            if (!CanPlace(cell)) return false;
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
            if (State!="idle" || !CanStart) return false;
            Done=Popped=LeftPops=RightPops=0;
            Elapsed=gap=0;
            LastResult=LastHand="";
            Array.Clear(Shows,0,Shows.Length); Array.Clear(Pops,0,Pops.Length); Array.Clear(SumK,0,SumK.Length);
            State="running";
            NextRound(true);
            return true;
        }

        void NextRound(bool first)
        {
            bubbleAge=0;
            for(int i=0;i<2;i++)
            {
                if(!UsesHand(i)) continue;
                if (forcedNext>=0 && lanes[i].allowed[forcedNext])
                {
                    cells[i]=forcedNext;
                    policies[i].Override(forcedNext);
                    forcedNext=-1;
                }
                else cells[i]=first ? policies[i].First(rng) : policies[i].Next(rng);
                Spawn(i);
            }
        }

        public void Pause()
        {
            if (State!="running") return;
            State="paused";
            Hide(0); Hide(1);
        }

        public void Resume()
        {
            if(State!="paused") return;
            State="running";
            bubbleAge=0;
            for(int i=0;i<2;i++) if(cells[i]>=0) Spawn(i);
        }

        public void Stop()
        {
            if(State=="idle") return;
            State="idle";
            Hide(0); Hide(1);
            cells[0]=cells[1]=-1;
            SaveQ();
        }

        void Update() => Advance(Time.deltaTime);

        public void Advance(float dt)
        {
            if(State!="running") return;
            Elapsed+=dt;
            if(Current<0)
            {
                if ((gap-=dt)<=0) NextRound(false);
                return;
            }
            bubbleAge+=dt;
            float radius=Settings.diameter*.5f;
            for(int i=0;i<2 && State=="running";i++)
            {
                if(!targets[i]) continue;
                var c=targets[i].transform.position;
                bool hit=false;
                Vector3? sample=null;
                if(Hands!=null && Hands.TryGetHand((Side)i,out var h))
                {
                    sample=h.pinchPoint;
                    hit=h.TouchesSphere(c,radius);
                }
                mq[i].Add(bubbleAge,sample);
                if(hit || bubbleAge>=Settings.lifetime) End(hit,i);
            }
        }

        void End(bool popped,int hand)
        {
            var res=mq[hand].Finish(bubbleAge,reference);
            var o=popped ? (res.valid ? BubbleOutcome.Pop(res.K) : new BubbleOutcome { popped=true })
                         : (res.valid ? BubbleOutcome.Miss() : BubbleOutcome.Invalid());
            int cell=cells[hand];
            Shows[cell]++;
            if(popped)
            {
                Pops[cell]++; Popped++;
                if(hand==0) LeftPops++; else RightPops++;
                if(res.valid) SumK[cell]+=res.K;
                PopFx(targets[hand].transform.position,hand);
            }
            LastHand=hand==0 ? "left" : "right";
            LastK=o.popped ? o.K : 0;
            LastReward=policies[hand].Report(cell,o);
            LastResult=!o.valid ? "invalid" : popped ? "pop" : "miss";
            Hide(hand);
            cells[hand]=-1;
            Done++;
            BubbleEnded?.Invoke(cell,o,res,LastReward);
            if(Done>=Settings.count) { Stop(); Finished?.Invoke(); }
            else if(Current<0) gap=.6f;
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
                    min = new Vector3(s.centerX-s.width / 2, r + 0.01f, s.near); size = new Vector3(s.width, 0, s.depth); break;
                case "wall":    // a vertical sheet half-way into the workspace
                    min = new Vector3(s.centerX-s.width / 2, s.baseHeight, s.near + s.depth * 0.5f); size = new Vector3(s.width, s.height, 0); break;
                default:
                    min = new Vector3(s.centerX-s.width / 2, s.baseHeight, s.near); size = new Vector3(s.width, s.height, s.depth); break;
            }
        }

        // Warp the two halves separately, keeping the chosen outer edges fixed.
        float LaneX(int cell)
        {
            float x=(Grid.Coord(cell).x+.5f)/Grid.nx-.5f;
            return Settings.width*x+Settings.midlineOffset*(1-2*Mathf.Abs(x));
        }

        public Vector3 CellWorld(int cell)
        {
            Box(out var min, out var size);
            var local = Grid.Centre(cell, min, size);
            if(Both) local.x=Settings.centerX+LaneX(cell);
            return table ? table.TransformPoint(local) : local;
        }

        void Spawn(int i)
        {
            var bubble=targets[i]=GameObject.CreatePrimitive(PrimitiveType.Sphere);
            bubble.name=i==0 ? "LeftBubble" : "RightBubble";
            var col=bubble.GetComponent<Collider>();
            col.enabled=false;
            if(Application.isPlaying) Destroy(col); else DestroyImmediate(col);
            if(bubbleMaterial)
            {
                var renderer=bubble.GetComponent<Renderer>();
                renderer.sharedMaterial=bubbleMaterial;
                var tint=HandColors.For((Side)i);
                tint.a=.77f;
                Labs.Fx.Tint(renderer,tint);
            }
            bubble.transform.SetParent(transform,false);
            bubble.transform.position=CellWorld(cells[i]);
            bubble.transform.localScale=Vector3.one*Settings.diameter;
            mq[i].Begin(bubble.transform.position);
        }

        void Hide(int i)
        {
            var bubble=targets[i];
            if(!bubble) return;
            bubble.SetActive(false);
            if(Application.isPlaying) Destroy(bubble); else DestroyImmediate(bubble);
            targets[i]=null;
        }

        public Vector3? Position(Side side) => targets[(int)side] ? targets[(int)side].transform.position : (Vector3?)null;
        public Vector3? BubblePosition => Position(Side.Left) ?? Position(Side.Right);

        void PopFx(Vector3 at,int i)
        {
            if(!Application.isPlaying) return;
            var popFx=bursts[i];
            var audioSrc=sounds[i];
            if (popFx == null)
            {
                var go = new GameObject("BubblePopFx");
                go.transform.SetParent(transform, false);
                popFx = bursts[i] = go.AddComponent<ParticleSystem>();
                popFx.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = popFx.main; main.playOnAwake = false; main.loop = false; main.startLifetime = 0.45f; main.startSpeed = 0.6f;
                main.startSize = 0.012f; main.duration = 0.2f; main.gravityModifier = 0.2f; main.startColor = HandColors.For((Side)i); main.simulationSpace=ParticleSystemSimulationSpace.World;
                var em = popFx.emission; em.rateOverTime = 0;
                var sh = popFx.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 0.03f;
                if (popMaterial) go.GetComponent<ParticleSystemRenderer>().sharedMaterial = popMaterial;
                audioSrc = sounds[i] = go.AddComponent<AudioSource>();
                audioSrc.spatialBlend = 1f; audioSrc.playOnAwake = false;
                audioSrc.clip = PopClip();
            }
            popFx.transform.position = at;
            popFx.Emit(40);
            audioSrc.transform.position = at;
            audioSrc.pitch = (i==0 ? .86f : 1.12f) + (float)rng.NextDouble()*.06f;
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
