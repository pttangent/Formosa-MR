using System.Collections.Generic;
using Formosa.MR.AdaptiveBubble;
using Formosa.MR.HandPhysics;
using Formosa.MR.HandTracking;
using Formosa.MR.Labs;
using Formosa.MR.RemoteControl;
using UnityEngine;

namespace Formosa.MR.Rehabilitation
{
    /// <summary>
    /// The MR Rehabilitation Scene: a calibrated virtual table surface over the real table, spawnable physics objects
    /// in table-local coordinates, a touch-target reaching task and the patient instruction / pairing display.
    /// Everything the therapist changes arrives through <see cref="IRehabScene"/> on the main thread.
    /// </summary>
    public sealed class RehabSceneController : MonoBehaviour, IRehabScene
    {
        [Header("Scene refs (wired by SceneBuilder)")]
        public Transform tableAnchor;          // table centre on the surface, +z away from the patient
        public GameObject tableVisual;         // surface + outline, shown once a pose exists
        public Transform objectsRoot;
        public Transform target;               // touch-task marker
        public Transform head;                 // CenterEyeAnchor
        public PatientDisplay display;
        public Material[] objectMaterials;
        public Material targetIdle, targetHit;
        public MonoBehaviour handSourceBehaviour; // OvrHandSource in the headset build
        public TableDetector detector;         // automatic table search (MRUK scene / depth)
        public BubbleGame bubbles;             // Adaptive Bubble Lab
        public Fx fx;                          // success / contact feedback, fingertip shadows
        public bool autoSurface = true;        // fingertip refinement only while reviewing an automatic scan

        Lab lab;
        public Lab ActiveLab => lab;
        public readonly SurfaceRefiner Refiner = new SurfaceRefiner();
        public string TrainingSide => labSide;
        int labReps = 12; string labSide = "right", labMode = "";

        public IHandSource Hands { get; set; }
        public readonly TableCalibrator Calibrator = new TableCalibrator();

        // task (touch targets on the table)
        string touchState = "idle";
        public string TaskKind { get; private set; } = "touch";
        public string TaskState => TaskKind == "bubbles" && bubbles ? bubbles.State : lab != null && TaskKind == lab.Kind ? lab.State : touchState;
        public string QTableDirectory;   // set by the session host (persistentDataPath/qtables)
        public string LayoutDirectory;   // set by the session host (persistentDataPath/layouts)

        // therapist placement + assistance
        public readonly List<Vector2> TargetPoints = new List<Vector2>();   // table-local x/z; empty = random targets
        public string TargetOrder { get; private set; } = "sequence";
        int targetIndex = -1;
        public readonly ReachEnvelope Reach = new ReachEnvelope();
        public bool ReachMeasuring { get; private set; }
        public string ReachHand { get; private set; } = "";
        float reachUntil, reachSeconds = 8f;
        public readonly TrunkMonitor Trunk = new TrunkMonitor();
        public TrunkSettings TrunkConfig { get; private set; } = new TrunkSettings();
        float trunkCueAt;
        Transform highlightRing;
        string highlightWhat = ""; int highlightId; float highlightUntil;
        public float TaskSeconds { get; private set; }
        public int Touches { get; private set; }
        public static readonly Vector2 ReachX = new Vector2(-0.25f, 0.25f), ReachZ = new Vector2(-0.12f, 0.15f);
        public const float TouchHeight = 0.07f;

        PhysicsParams physics = new PhysicsParams();
        PhysicsMaterial physicsMaterial;
        readonly Dictionary<int, Rigidbody> objects = new Dictionary<int, Rigidbody>();
        readonly Dictionary<int, string> objectKinds = new Dictionary<int, string>();
        int nextObjectId = 1;
        Pose adjustBase;
        public int HeightOffsetMm { get; private set; }
        int confirmedOffset;
        bool lockedHeight;
        Vector3 confirmedScale;

        public void SetHeightOffset(int mm)
        {
            if (TaskState != "idle" || !tableVisual || !tableVisual.activeSelf ||
                (Calibrator.Stage != "review" && !calibrated)) return;
            int next = Mathf.Clamp(mm,-50,50);
            AdjustCalibration(0,(next-HeightOffsetMm)*.001f,0,0);
            HeightOffsetMm = next;

        }
        bool calibrated;
        GrabParams grab = new GrabParams();
        public readonly HandGrabber[] Grabbers = { new HandGrabber(Side.Left), new HandGrabber(Side.Right) };
        public event System.Action<HandGrabber, int, bool> GrabChanged;   // grabber, object id, grabbed?
        public string View { get; private set; } = "off";
        public static readonly Vector2 DefaultTableSize = new Vector2(0.9f, 0.6f);
        float fps = 72f, hitFlash;
        Vector3 baseGravity = new Vector3(0, -9.81f, 0);
        readonly System.Random rng = new System.Random();
        readonly HandContactRig[] pushers = new HandContactRig[2];

        public bool IsCalibrated => calibrated;

        bool initialized;
        void Awake() => Init();

        /// <summary>Idempotent setup (Awake; tests call it directly in Edit Mode).</summary>
        public void Init()
        {
            if (initialized) return;
            initialized = true;
            if (Hands == null && handSourceBehaviour is IHandSource hs) Hands = hs;
            physicsMaterial = new PhysicsMaterial("RehabObject") { frictionCombine = PhysicsMaterialCombine.Average, bounceCombine = PhysicsMaterialCombine.Maximum };
            ApplyPhysics(physics);
            if (tableVisual) tableVisual.SetActive(false);
            if (target) target.gameObject.SetActive(false);
            for (int i = 0; i < 2; i++) pushers[i] = new HandContactRig(transform,(Side)i);
            if (detector) detector.OnResult = OnDetected;
            var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = "HighlightRing";
            KillCollider(ring);
            ring.transform.SetParent(transform, false);
            if (targetHit) ring.GetComponent<Renderer>().sharedMaterial = targetHit;
            ring.SetActive(false);
            highlightRing = ring.transform;
            if (fx) { fx.Hands = Hands; fx.table = tableAnchor; }
            if (bubbles) { bubbles.table = tableAnchor; bubbles.Hands = Hands; bubbles.Finished += () => { if (display) display.ShowInstruction($"完成！共戳破 {bubbles.Popped} 顆泡泡", 6); }; }
            foreach (var g in Grabbers)
            {
                g.Grabbed += (gr, rb) => { IgnorePusher(gr, rb, true); GrabChanged?.Invoke(gr, IdOf(rb), true); };
                g.Released += (gr, rb) => { IgnorePusher(gr, rb, false); GrabChanged?.Invoke(gr, IdOf(rb), false); };
            }
        }

        // Every therapist-placed touch target is marked on the table (numbered order), so the patient and the
        // therapist see the whole layout; the active one is the full target. Hidden during other levels.
        readonly List<Transform> targetMarks = new List<Transform>();
        public int TargetMarksShown { get; private set; }
        void ShowTargetMarks()
        {
            bool show = calibrated && tableVisual && tableVisual.activeSelf && (TaskState == "idle" || TaskKind == "touch");
            int n = show ? TargetPoints.Count : 0;
            while (targetMarks.Count < n)
            {
                var m = Fx.Make(PrimitiveType.Cylinder, tableAnchor, Vector3.zero, new Vector3(.06f, .0015f, .06f), Palette.Gold);
                m.name = "Target mark";
                Fx.Ring(m.transform);
                targetMarks.Add(m.transform);
            }
            for (int i = 0; i < targetMarks.Count; i++)
            {
                bool on = i < n && !(TaskKind == "touch" && touchState == "running" && i == targetIndex);
                targetMarks[i].gameObject.SetActive(on);
                if (on) targetMarks[i].localPosition = new Vector3(TargetPoints[i].x, .002f, TargetPoints[i].y);
            }
            TargetMarksShown = n;
        }

        void Update()
        {
            fps = Mathf.Lerp(fps, 1f / Mathf.Max(Time.unscaledDeltaTime, 1e-4f), 0.05f);
            ShowTargetMarks();
            if (Hands != null)
            {
                if (Calibrator.Stage == "waiting_for_hands" || Calibrator.Stage == "sampling")
                {
                    Calibrator.Tick(Hands, Time.deltaTime);
                    if (Calibrator.Stage == "review")
                    {
                        ShowTablePose(Calibrator.Result, Calibrator.Size);
                        if (display) display.ShowInstruction("請核對桌面高度", 4);
                    }
                }
            }
            if (Calibrator.Stage == "review") RefineSurface(Time.deltaTime);
            TickTask(Time.deltaTime);
            TickAssist(Time.time, Time.deltaTime);
        }

        /// <summary>Applies the fingertip-contact height correction (also callable from tests).</summary>
        public float RefineSurface(float dt)
        {
            // A confirmed pose is immutable until another explicit calibration.
            if (!autoSurface || lockedHeight || Calibrator.Stage != "review" ||
                Calibrator.Mode != "auto" || TaskState != "idle") return 0;
            var vs = tableVisual ? tableVisual.transform.localScale : Vector3.one;
            float shift = Refiner.Step(Hands, tableAnchor, new Vector2(vs.x * DefaultTableSize.x, vs.z * DefaultTableSize.y), dt);
            if (shift != 0) tableAnchor.position += tableAnchor.up * shift;
            return shift;
        }

        // The rendered hands follow the physics hands while they hold equipment.
        void LateUpdate()
        {
            if (handSourceBehaviour is not OvrHandSource ovr) return;
            var physical = lab as PhysicalLab;
            for (int i = 0; i < 2; i++)
            {
                if (physical != null && physical.State == "running" && physical.HandShift(i, out var from, out var to, out var turn))
                    ovr.SetShift((Side)i, from, to, turn);
                else ovr.ClearShift((Side)i);
            }
        }

        void FixedUpdate()
        {
            var equipment = lab as PhysicalLab;
            bool sandbox = equipment != null && equipment.State != "idle";
            for (int i=0;i<2;i++)
            {
                Grabbers[i].only = objectsRoot;
                // Free objects stay graspable during levels; a hand already holding a level part leaves them alone.
                if (Hands!=null && !(sandbox && equipment.Holds(i))) Grabbers[i].Step(Hands,grab,Time.fixedDeltaTime);
                else Grabbers[i].Release();
                if (Hands!=null && Hands.TryGetHand((Side)i,out var sample))
                    pushers[i].Move(sample,Time.fixedDeltaTime);
                else pushers[i].Disable();
            }
            if (sandbox) equipment.PhysicsStep(Time.fixedDeltaTime, pushers);
        }

        // ------------------------------------------------------------ grabbing
        public GrabParams ApplyGrab(GrabParams p)
        {
            grab = p.Clamped();
            foreach (var g in Grabbers)
            {
                if (g.Held == null) continue;
                if (g.Mode == "pinch" && !grab.allowPinch || g.Mode == "grip" && !grab.allowGrip) g.Release();
            }
            return grab;
        }

        void IgnorePusher(HandGrabber g, Rigidbody rb, bool ignore)
        {
            pushers[(int)g.side].Ignore(rb,ignore);
        }

        int IdOf(Rigidbody rb)
        {
            foreach (var kv in objects) if (kv.Value == rb) return kv.Key;
            return 0;
        }

        /// <summary>Test hook: run the grabbers once with an explicit step.</summary>
        public void StepGrab(float dt) { if (Hands != null) foreach (var g in Grabbers) g.Step(Hands, grab, dt); }

        // ------------------------------------------------------------ calibration
        public void StartCalibration(string mode)
        {
            var hp = head ? new Pose(head.position, head.rotation) : new Pose(new Vector3(0, 1.2f, 0), Quaternion.identity);
            Calibrator.Begin(mode, hp);
            if (Calibrator.Stage == "review") ShowTablePose(Calibrator.Result, Calibrator.Size);
            if (mode == "auto")
            {
                if (detector) detector.Detect();
                else Calibrator.FailDetected("no_detector");
            }
            if (display)
                display.ShowInstruction(mode == "both_hands" ? "請將雙手手掌平放在桌面上，保持不動" :
                                        mode == "one_hand" ? "請將一隻手掌平放在桌面上，保持不動" :
                                        mode == "auto" ? "請看向桌面，正在尋找桌子" : "治療師正在調整桌面位置", 0);
        }

        /// <summary>Called by the detector (or tests) when the automatic search ends.</summary>
        public void OnDetected(TableDetection.Result? r, string reason)
        {
            if (Calibrator.Stage != "detecting") return;
            if (r.HasValue)
            {
                Calibrator.AcceptDetected(r.Value.pose, r.Value.size, r.Value.quality, r.Value.source);
                if (Calibrator.Stage == "review") ShowTablePose(Calibrator.Result, Calibrator.Size);
                if (display) display.ShowInstruction("請核對桌面高度", 4);
            }
            else
            {
                Calibrator.FailDetected(reason ?? "not_found");
                if (display) display.ShowInstruction("找不到桌面，請改用手掌校準", 5);
            }
        }

        void ShowTablePose(Pose p, Vector2 size)
        {
            HeightOffsetMm = 0;
            lockedHeight = false;
            Refiner.Reset();
            tableAnchor.SetPositionAndRotation(p.position, p.rotation);
            if (tableVisual)
            {
                tableVisual.SetActive(true);
                tableVisual.transform.localScale = new Vector3(Mathf.Clamp(size.x, 0.3f, 2f) / DefaultTableSize.x, 1, Mathf.Clamp(size.y, 0.3f, 1.5f) / DefaultTableSize.y);
            }
        }

        public void AdjustCalibration(float dx, float dy, float dz, float yawDeg)
        {
            if (!tableVisual || !tableVisual.activeSelf) return;
            lockedHeight = true;
            Refiner.Reset();
            // dx/dz are in the table's own frame (right / away from the patient)
            tableAnchor.position += tableAnchor.right * dx + Vector3.up * dy + tableAnchor.forward * dz;
            tableAnchor.rotation = Quaternion.AngleAxis(yawDeg, Vector3.up) * tableAnchor.rotation;
        }

        public bool ConfirmCalibration(out string error)
        {
            error = null;
            if (Calibrator.Stage != "review" && !(calibrated && tableVisual.activeSelf)) { error = "nothing_to_confirm"; return false; }
            if (Calibrator.Stage is "detecting" or "waiting_for_hands" or "sampling")
            { error = "nothing_to_confirm"; return false; }
            Calibrator.Confirm();
            calibrated = true;
            lockedHeight = true;
            Refiner.Reset();
            confirmedOffset = HeightOffsetMm;
            confirmedScale = tableVisual.transform.localScale;
            adjustBase = new Pose(tableAnchor.position, tableAnchor.rotation);
            if (display) display.ShowInstruction("桌面校準完成", 3);
            if (exploreObjects && objects.Count == 0 && TaskState == "idle") SpawnExploreSet();
            return true;
        }

        // ------------------------------------------------------------ free exploration
        public bool exploreObjects;   // the headset scene turns this on (SceneBuilder)
        readonly List<int> exploreSet = new List<int>();
        /// <summary>A few things to pick up and press while the therapist sets up: near edge, in easy reach.</summary>
        public void SpawnExploreSet()
        {
            exploreSet.Clear();
            float z = -Mathf.Min(.14f, DefaultTableSize.y * tableVisual.transform.localScale.z * .5f - .1f);
            string[] kinds = { "cube", "sphere", "cylinder", "button" };
            for (int i = 0; i < kinds.Length; i++)
            {
                int id = SpawnObject(kinds[i], -.18f + i * .12f, z);
                if (id > 0) exploreSet.Add(id);
            }
        }
        /// <summary>The starter set makes way when a level starts; objects the therapist placed stay.</summary>
        void ClearExploreSet()
        {
            foreach (var id in exploreSet) RemoveObject(id);
            exploreSet.Clear();
        }

        public bool MoveItem(int id, float x, float z) => lab != null && lab.State != "idle" && lab.MoveItem(id, x, z);

        // Taking the headset off (or leaving the app) pauses a running set, so it never runs on unattended.
        void OnApplicationPause(bool paused) { if (paused && TaskState == "running") PauseTask(); }

        public void CancelCalibration()
        {
            Calibrator.Cancel();
            Refiner.Reset();
            lockedHeight = true;
            if (calibrated)
            {
                tableAnchor.SetPositionAndRotation(adjustBase.position, adjustBase.rotation);
                tableVisual.transform.localScale = confirmedScale;
                HeightOffsetMm = confirmedOffset;
            }
            else if (tableVisual) tableVisual.SetActive(false);
            if (display) display.ClearInstruction();
        }

        // ------------------------------------------------------------ objects + physics
        public void ResetScene()
        {
            foreach (var g in Grabbers) g.Release();
            foreach (var rb in objects.Values) if (rb) Kill(rb.gameObject);
            objects.Clear(); objectKinds.Clear();
            StopTask();
        }

        public int SpawnObject(string kind, float x, float z)
        {
            if (!tableVisual || !tableVisual.activeSelf) return -1;
            PrimitiveType type;
            if (kind == "button") return SpawnButton(x, z);
            switch (kind) { case "cube": type = PrimitiveType.Cube; break; case "sphere": type = PrimitiveType.Sphere; break; case "cylinder": type = PrimitiveType.Cylinder; break; default: return -1; }
            if (objects.Count >= 20) return -1;
            var go = GameObject.CreatePrimitive(type);
            int id = nextObjectId++;
            go.name = $"{kind}_{id}";
            go.transform.SetParent(objectsRoot, true);
            float size = 0.05f * physics.objectScale;
            go.transform.localScale = type == PrimitiveType.Cylinder ? new Vector3(size, size * 0.5f, size) : Vector3.one * size;
            RoundedParts.Apply(go, type);
            go.transform.SetPositionAndRotation(tableAnchor.TransformPoint(new Vector3(x, size * 0.5f + 0.02f, z)), tableAnchor.rotation);
            if (objectMaterials != null && objectMaterials.Length > 0) go.GetComponent<Renderer>().sharedMaterial = objectMaterials[(id - 1) % objectMaterials.Length];
            go.GetComponent<Collider>().sharedMaterial = physicsMaterial;
            var rb = go.AddComponent<Rigidbody>();
            ApplyTo(rb);
            SoundingPart.Attach(go,type,type==PrimitiveType.Cube ? SurfaceAudio.Sound.Wood :
                type==PrimitiveType.Cylinder ? SurfaceAudio.Sound.Metal : SurfaceAudio.Sound.Polymer);
            objects[id] = rb; objectKinds[id] = kind;
            Fx.Shadow(go.transform, size * 1.5f);
            return id;
        }

        int SpawnButton(float x, float z)
        {
            if (objects.Count >= 20) return -1;
            int id = nextObjectId++;
            var go = new GameObject($"button_{id}");
            go.transform.SetParent(objectsRoot, true);
            go.transform.SetPositionAndRotation(tableAnchor.TransformPoint(new Vector3(x, 0, z)), tableAnchor.rotation);
            var rb = go.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            PushButton.Build(go, Hands);
            objects[id] = rb; objectKinds[id] = "button";
            Fx.Shadow(go.transform, PushButton.Radius * 3);
            return id;
        }

        public bool RemoveObject(int id)
        {
            if (!objects.TryGetValue(id, out var rb)) return false;
            foreach (var g in Grabbers) if (g.Held == rb) g.Release();
            if (rb) Kill(rb.gameObject);
            objects.Remove(id); objectKinds.Remove(id);
            return true;
        }

        public PhysicsParams ApplyPhysics(PhysicsParams p)
        {
            physics = p.Clamped();
            Physics.gravity = baseGravity * physics.gravityScale;
            physicsMaterial.dynamicFriction = physics.friction;
            physicsMaterial.staticFriction = Mathf.Min(1f, physics.friction * 1.1f);
            physicsMaterial.bounciness = physics.bounciness;
            foreach (var rb in objects.Values) if (rb) ApplyTo(rb);
            if (target) target.localScale = new Vector3(physics.targetRadius * 2f, 0.004f, physics.targetRadius * 2f);
            return physics;
        }

        void ApplyTo(Rigidbody rb)
        {
            rb.mass = physics.mass;
            rb.linearDamping = physics.damping;
            rb.angularDamping = Mathf.Max(0.05f, physics.damping);
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.WakeUp();
        }

        static void KillCollider(GameObject go) { var c = go.GetComponent<Collider>(); if (Application.isPlaying) Destroy(c); else DestroyImmediate(c); }

        static void Kill(GameObject go) { if (Application.isPlaying) Destroy(go); else DestroyImmediate(go); }

        // ------------------------------------------------------------ instructions
        public void ShowInstruction(string text, float seconds) { if (display) display.ShowInstruction(text, seconds); }
        public void ClearInstruction() { if (display) display.ClearInstruction(); }

        // ------------------------------------------------------------ task
        public int CompensatedTouches { get; private set; }

        public bool StartTask(string kind, out string error)
        {
            error = null;
            if (TaskState != "idle") { error = "task_active"; return false; }
            if (Calibrator.Stage is "detecting" or "waiting_for_hands" or "sampling" or "review")
            {
                if (!calibrated) { error="calibration_required"; return false; }
                CancelCalibration();
            }
            SetTrunkBaseline();   // seated posture at the start of the set
            Trunk.ResetEvents();
            if(kind=="equipment" && System.Array.IndexOf(EquipmentLab.Modes,labMode)<0)
            { error="bad_mode"; return false; }
            if (LabCatalog.IsLab(kind))
            {
                if (!tableVisual || !tableVisual.activeSelf) { error = "calibration_required"; return false; }
                lab?.End();
                lab = LabCatalog.Create(kind);
                var vs = tableVisual.transform.localScale;
                var ctx = new LabContext
                {
                    table = tableAnchor, hands = Hands, grab = grab,
                    tableSize = new Vector2(vs.x * DefaultTableSize.x, vs.z * DefaultTableSize.y),
                    targets = TargetPoints, targetOrder = TargetOrder,
                    postureOk = () => !(TrunkConfig.strict && Trunk.Over),
                    say = (t, sec) => { if (display) display.ShowInstruction(t, sec); },
                    configureBody = ApplyTo,
                    isHeld = rb => Grabbers[0].Held == rb || Grabbers[1].Held == rb,
                    handBusy = i => Grabbers[i].Held != null,
                    side = labSide, mode = labMode, equipment = labEquipment.Clamped(),
                };
                TaskKind = kind;
                lab.Scored += (l, what, at) => Touches = l.Successes;
                ClearExploreSet();
                lab.Begin(ctx, labReps);
                Touches = 0;
                return true;
            }
            if (kind == "bubbles")
            {
                if (!bubbles) { error = "bubbles_unavailable"; return false; }
                bubbles.Hands = Hands; bubbles.table = tableAnchor;
                TaskKind = "bubbles";
                if (!bubbles.StartSet()) { error = "no_allowed_cells"; return false; }
                if (display) display.ShowInstruction(bubbles.Both ? "左手碰藍色，右手碰橘色" :
                    bubbles.Settings.hand=="left" ? "左手碰藍色泡泡" : "右手碰橘色泡泡",4);
                return true;
            }
            TaskKind = "touch";
            touchState = "running"; TaskSeconds = 0; Touches = 0; targetIndex = -1; CompensatedTouches = 0;
            PlaceTarget();
            if (display) display.ShowInstruction("請用手碰觸桌上的目標", 4);
            return true;
        }

        /// <summary>Touch task shortcut (tests, older callers).</summary>
        public void StartTask() => StartTask("touch", out _);

        public void PauseTask()
        {
            if (TaskState != "running") return;
            if (TaskKind == "bubbles") bubbles.Pause();
            else if (lab != null && TaskKind == lab.Kind) lab.Pause();
            else { touchState = "paused"; if (target) target.gameObject.SetActive(false); }
            if (display) display.ShowInstruction("訓練暫停，請放鬆", 0);
        }

        public void ResumeTask()
        {
            if (TaskState != "paused") return;
            if (Calibrator.Stage is "detecting" or "waiting_for_hands" or "sampling" or "review")
                CancelCalibration();
            if (TaskKind == "bubbles") bubbles.Resume();
            else if (lab != null && TaskKind == lab.Kind) lab.Resume();
            else { touchState = "running"; if (target) target.gameObject.SetActive(true); }
            if (display) display.ClearInstruction();
        }

        public void StopTask()
        {
            if (TaskState == "idle") return;
            if (lab != null && TaskKind == lab.Kind) { lab.End(); if (display) display.ShowInstruction($"訓練結束，{lab.Title} 完成 {lab.Successes} 次", 5); return; }
            if (TaskKind == "bubbles") { bubbles.Stop(); if (display) display.ShowInstruction($"訓練結束，戳破 {bubbles.Popped}/{bubbles.Done} 顆", 5); return; }
            touchState = "idle";
            if (target) target.gameObject.SetActive(false);
            if (display) display.ShowInstruction($"訓練結束，完成 {Touches} 次", 5);
        }

        // ------------------------------------------------------------ Adaptive Bubble Lab
        public void SetSubject(SubjectInfo s)
        {
            if (bubbles) bubbles.SetSubject(SessionFileLog.SafeName(s.subjectId), QTableDirectory);
        }

        public BubbleSettings ApplyBubbleSettings(BubbleSettings requested, out string error)
        {
            error = null;
            if (!bubbles) { error = "bubbles_unavailable"; return null; }
            if (bubbles.State != "idle") { error = "task_active"; return bubbles.Settings; }
            return bubbles.Configure(requested);
        }

        public void SetBubbleForbidden(int[] cells) { if (bubbles) bubbles.SetForbidden(cells); }
        public bool ForceNextBubble(int cell) => bubbles && bubbles.ForceNext(cell);
        public void ResetBubbleLearning() { if (bubbles) bubbles.ResetQ(); }

        void PlaceTarget()
        {
            if (!target) return;
            if (TargetPoints.Count > 0)
            {
                targetIndex = TargetOrder == "random" && TargetPoints.Count > 1
                    ? (targetIndex + 1 + rng.Next(TargetPoints.Count - 1)) % TargetPoints.Count
                    : (targetIndex + 1) % TargetPoints.Count;
                var tp = TargetPoints[targetIndex];
                target.position = tableAnchor.TransformPoint(new Vector3(tp.x, 0.004f, tp.y));
                target.rotation = tableAnchor.rotation;
                target.gameObject.SetActive(true);
                return;
            }
            Vector3 local, prev = tableAnchor.InverseTransformPoint(target.position);
            int guard = 0;
            do
            {
                local = new Vector3(Mathf.Lerp(ReachX.x, ReachX.y, (float)rng.NextDouble()), 0.004f, Mathf.Lerp(ReachZ.x, ReachZ.y, (float)rng.NextDouble()));
            } while ((new Vector2(local.x - prev.x, local.z - prev.z)).magnitude < 0.12f && ++guard < 20);
            target.position = tableAnchor.TransformPoint(local);
            target.rotation = tableAnchor.rotation;
            target.gameObject.SetActive(true);
        }

        /// <summary>Advances the task; also callable from tests with an explicit dt.</summary>
        Formosa.MR.Labs.EquipmentSettings labEquipment = new Formosa.MR.Labs.EquipmentSettings();
        public void ConfigureEquipment(Formosa.MR.Labs.EquipmentSettings settings) => labEquipment = (settings ?? new Formosa.MR.Labs.EquipmentSettings()).Clamped();
        public void ConfigureLab(int reps, string side, string mode) { labReps = Mathf.Clamp(reps, 1, 200); labSide = side == "left" ? "left" : "right"; labMode = mode ?? ""; }

        public void TickTask(float dt)
        {
            if (lab != null && TaskKind == lab.Kind) { lab.Tick(dt); if (lab.State != "idle") TaskSeconds = lab.Seconds; Touches = lab.Successes; return; }
            if (hitFlash > 0 && (hitFlash -= dt) <= 0 && target) target.GetComponent<Renderer>().sharedMaterial = targetIdle;
            if (TaskKind != "touch" || touchState != "running" || Hands == null || !target) return;
            TaskSeconds += dt;
            var t = tableAnchor.InverseTransformPoint(target.position);
            for (int i = 0; i < 2; i++)
            {
                if (!Hands.TryGetHand((Side)i, out var hs)) continue;
                var lp = tableAnchor.InverseTransformPoint(hs.palm);
                var tipL = tableAnchor.InverseTransformPoint(hs.indexTip);
                bool palmHit = lp.y < TouchHeight && new Vector2(lp.x - t.x, lp.z - t.z).magnitude < physics.targetRadius;
                bool tipHit = tipL.y < 0.025f && new Vector2(tipL.x - t.x, tipL.z - t.z).magnitude < physics.targetRadius;
                if (palmHit || tipHit)
                {
                    if (TrunkConfig.strict && Trunk.Over)
                    {
                        // shaping: a reach made by leaning does not count; the target stays until reached with the arm
                        CompensatedTouches++;
                        if (display && Time.time >= trunkCueAt) { display.ShowInstruction("身體坐正，用手臂伸過去", 3); trunkCueAt = Time.time + 4f; }
                        break;
                    }
                    Touches++;
                    if (targetHit) { target.GetComponent<Renderer>().sharedMaterial = targetHit; hitFlash = 0.25f; }
                    Fx.Success(target.position, Palette.Teal);
                    PlaceTarget();
                    break;
                }
            }
        }

        // ------------------------------------------------------------ therapist placement + assistance
        Vector2 TableXZ(Vector3 world) { var l = tableAnchor.InverseTransformPoint(world); return new Vector2(l.x, l.z); }

        public bool MoveObject(int id, float x, float z)
        {
            if (!objects.TryGetValue(id, out var rb) || !rb) return false;
            foreach (var g in Grabbers) if (g.Held == rb) g.Release();
            float half = objectKinds[id] == "button" ? -0.01f : rb.transform.lossyScale.y * 0.5f;
            if (!rb.isKinematic) { rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }
            var p = tableAnchor.TransformPoint(new Vector3(x, half + 0.01f, z));
            rb.position = p; rb.transform.position = p;
            rb.rotation = tableAnchor.rotation; rb.transform.rotation = tableAnchor.rotation;
            return true;
        }

        public bool Highlight(string what, int objectId, float seconds)
        {
            if (string.IsNullOrEmpty(what)) { highlightWhat = ""; highlightRing.gameObject.SetActive(false); return true; }
            if (what == "object" && (!objects.TryGetValue(objectId, out var rb) || !rb)) return false;
            if (what == "target" && (!target || !target.gameObject.activeSelf)) return false;
            if (what != "object" && what != "target") return false;
            highlightWhat = what; highlightId = objectId; highlightUntil = Time.time + seconds;
            highlightRing.gameObject.SetActive(true);
            PlaceHighlight(Time.time);
            return true;
        }

        void PlaceHighlight(float now)
        {
            Vector3? at = null; float size = 0.08f;
            if (highlightWhat == "object" && objects.TryGetValue(highlightId, out var rb) && rb) { at = rb.position; size = rb.transform.lossyScale.x * 2.2f; }
            else if (highlightWhat == "target" && target && target.gameObject.activeSelf) { at = target.position; size = physics.targetRadius * 3f; }
            if (!at.HasValue) { highlightWhat = ""; highlightRing.gameObject.SetActive(false); return; }
            var onTable = tableAnchor.InverseTransformPoint(at.Value); onTable.y = 0.002f;
            float pulse = 1f + 0.15f * Mathf.Sin(now * 6f);
            highlightRing.SetPositionAndRotation(tableAnchor.TransformPoint(onTable), tableAnchor.rotation);
            highlightRing.localScale = new Vector3(size * pulse, 0.002f, size * pulse);
        }

        public void SetTargets(PlacedItem[] points, string order)
        {
            TargetPoints.Clear();
            if (points != null) foreach (var p in points) TargetPoints.Add(new Vector2(p.x, p.z));
            TargetOrder = order == "random" ? "random" : "sequence";
            targetIndex = -1;
            if (touchState != "idle" && TaskKind == "touch") PlaceTarget();
        }

        public bool StartReachMeasure(string hand, out string error)
        {
            error = null;
            if (!IsCalibrated && !(tableVisual && tableVisual.activeSelf)) { error = "calibration_required"; return false; }
            if (TaskState == "running") { error = "task_active"; return false; }
            var headXZ = head ? TableXZ(head.position) : new Vector2(0, -0.45f);
            Reach.Begin(headXZ);
            ReachHand = hand; ReachMeasuring = true; reachUntil = Time.time + reachSeconds;
            if (display) display.ShowInstruction("請用" + (hand == "left" ? "左" : "右") + "手往前、往左、往右盡量伸遠，身體保持坐正", reachSeconds);
            return true;
        }

        public TrunkSettings ApplyTrunk(TrunkSettings s)
        {
            TrunkConfig = new TrunkSettings { threshold = Mathf.Clamp(s.threshold, 0.02f, 0.2f), cue = s.cue, strict = s.strict };
            Trunk.threshold = TrunkConfig.threshold;
            return TrunkConfig;
        }

        public bool SetTrunkBaseline()
        {
            if (!head || !(tableVisual && tableVisual.activeSelf)) return false;
            Trunk.SetBaseline(TableXZ(head.position));
            return true;
        }

        /// <summary>Per-frame assistance (also called by tests with explicit times).</summary>
        public void TickAssist(float now, float dt)
        {
            if (head && tableVisual && tableVisual.activeSelf)
            {
                bool was = Trunk.Over;
                Trunk.Update(TableXZ(head.position));
                if (!was && Trunk.Over && TrunkConfig.cue && TaskState == "running" && display && now >= trunkCueAt)
                {
                    display.ShowInstruction("請背靠椅背，用手臂伸出去", 3);
                    trunkCueAt = now + 4f;
                }
            }
            if (ReachMeasuring)
            {
                var side = ReachHand == "left" ? Side.Left : Side.Right;
                if (Hands != null && Hands.TryGetPalm(side, out var p)) Reach.Add(TableXZ(p));
                if (now >= reachUntil) ReachMeasuring = false;
            }
            if (highlightWhat != "")
            {
                if (now >= highlightUntil) { highlightWhat = ""; highlightRing.gameObject.SetActive(false); }
                else PlaceHighlight(now);
            }
        }

        /// <summary>Test hook: finish a reach measurement now.</summary>
        public void EndReachMeasure() => ReachMeasuring = false;

        // --- saved arrangements (table-local, per headset)
        string LayoutPath(string name) => string.IsNullOrEmpty(LayoutDirectory) ? null : System.IO.Path.Combine(LayoutDirectory, name + ".json");

        public bool SaveLayout(string name, out string error)
        {
            error = null;
            var path = LayoutPath(name); if (path == null) { error = "no_storage"; return false; }
            var l = new SavedLayout { name = name, order = TargetOrder };
            var items = new List<PlacedItem>();
            foreach (var kv in objects) if (kv.Value) { var xz = TableXZ(kv.Value.position); items.Add(new PlacedItem { kind = objectKinds[kv.Key], x = xz.x, z = xz.y }); }
            l.items = items.ToArray();
            var ts = new List<PlacedItem>(); foreach (var t in TargetPoints) ts.Add(new PlacedItem { kind = "target", x = t.x, z = t.y });
            l.targets = ts.ToArray();
            try { System.IO.Directory.CreateDirectory(LayoutDirectory); System.IO.File.WriteAllText(path, JsonUtility.ToJson(l)); }
            catch (System.Exception e) { error = "save_failed"; Debug.LogWarning(e.Message); return false; }
            return true;
        }

        public bool LoadLayout(string name, out string error)
        {
            error = null;
            var path = LayoutPath(name);
            if (path == null || !System.IO.File.Exists(path)) { error = "no_such_layout"; return false; }
            if (TaskState == "running") { error = "task_active"; return false; }
            if (!(tableVisual && tableVisual.activeSelf)) { error = "calibration_required"; return false; }
            var l = JsonUtility.FromJson<SavedLayout>(System.IO.File.ReadAllText(path));
            foreach (var g in Grabbers) g.Release();
            foreach (var rb in objects.Values) if (rb) Kill(rb.gameObject);
            objects.Clear(); objectKinds.Clear();
            foreach (var it in l.items ?? new PlacedItem[0]) SpawnObject(it.kind, it.x, it.z);
            SetTargets(l.targets, l.order);
            return true;
        }

        public bool DeleteLayout(string name)
        {
            var path = LayoutPath(name);
            if (path == null || !System.IO.File.Exists(path)) return false;
            System.IO.File.Delete(path);
            return true;
        }

        public string[] LayoutNames()
        {
            if (string.IsNullOrEmpty(LayoutDirectory) || !System.IO.Directory.Exists(LayoutDirectory)) return new string[0];
            var files = System.IO.Directory.GetFiles(LayoutDirectory, "*.json");
            var names = new string[files.Length];
            for (int i = 0; i < files.Length; i++) names[i] = System.IO.Path.GetFileNameWithoutExtension(files[i]);
            System.Array.Sort(names);
            return names;
        }

        void FillAssist(StateMessage s)
        {
            var ts = new List<PlacedItem>(); foreach (var t in TargetPoints) ts.Add(new PlacedItem { kind = "target", x = t.x, z = t.y });
            s.targets = ts.ToArray(); s.targetOrder = TargetOrder; s.targetIndex = targetIndex;
            s.highlight = highlightWhat == "object" ? "object:" + highlightId : highlightWhat;
            s.reach.measuring = ReachMeasuring; s.reach.hand = ReachHand;
            s.reach.progress = ReachMeasuring ? Mathf.Clamp01(1f - (reachUntil - Time.time) / reachSeconds) : (Reach.Max > 0 ? 1 : 0);
            s.reach.originX = Reach.origin.x; s.reach.originZ = Reach.origin.y;
            s.reach.sectors = (float[])Reach.sectors.Clone();
            s.trunk.settings = TrunkConfig; s.trunk.baseline = Trunk.HasBaseline; s.trunk.over = Trunk.Over;
            s.trunk.lateral = Trunk.Offset.x; s.trunk.forward = Trunk.Offset.y; s.trunk.events = Trunk.Events;
            s.layouts = LayoutNames();
        }

        void FillBubble(BubbleState b)
        {
            var g = bubbles.Grid;
            b.settings = bubbles.Settings; b.state = bubbles.State;
            b.nx = g.nx; b.ny = g.ny; b.nz = g.nz;
            var forb = new List<int>(); var cool = new List<int>();
            b.meanK = new float[g.Count]; b.qmax = new float[g.Count];
            for (int i = 0; i < g.Count; i++)
            {
                if (!bubbles.Mask.allowed[i]) forb.Add(i);
                else if (bubbles.Mask.Cooling(i)) cool.Add(i);
                b.meanK[i] = bubbles.Pops[i] > 0 ? bubbles.SumK[i] / bubbles.Pops[i] : 0;
                b.qmax[i] = bubbles.Agent != null ? bubbles.Agent.CellValue(i) : 0;
            }
            b.forbidden = forb.ToArray(); b.cooling = cool.ToArray();
            b.shows = bubbles.Shows; b.pops = bubbles.Pops;
            b.current = bubbles.State == "idle" ? -1 : bubbles.Current;
            b.leftCell=bubbles.LeftCell; b.rightCell=bubbles.RightCell;
            b.leftPops=bubbles.LeftPops; b.rightPops=bubbles.RightPops;
            b.done = bubbles.Done; b.popped = bubbles.Popped; b.elapsed = bubbles.Elapsed;
            b.lastK = bubbles.LastK; b.lastReward = bubbles.LastReward; b.lastResult = bubbles.LastResult;
            b.epsilon = bubbles.Agent != null ? bubbles.Agent.Epsilon : 0;
            b.qSteps = bubbles.Agent != null ? bubbles.Agent.Steps : 0;
            b.ruleLevel = bubbles.Policy is RulePolicy rp ? rp.Level : -1;
        }

        // ------------------------------------------------------------ status
        public void SetControllerConnected(bool connected) { if (display) display.SetPaired(connected); }
        public bool SetView(string source, out string error)
        {
            error = null;
            if (source == "headset")
            {
                if (!RemoteControl.HeadsetCapture.Supported) { error = "headset_view_unsupported"; return false; }
                RemoteControl.HeadsetCapture.Start();
                if (display && RemoteControl.HeadsetCapture.Status != "running") display.ShowInstruction("請在頭顯中按「開始」，允許與治療師分享畫面", 15);
            }
            else if (View == "headset") RemoteControl.HeadsetCapture.Stop();
            View = source;
            return true;
        }

        public void FillState(StateMessage s)
        {
            s.calibration = calibrated && (Calibrator.Stage == "done" || Calibrator.Stage == "none") ? "done" : Calibrator.Stage;
            s.calibrationMode = Calibrator.Mode;
            s.calibrationProgress = Calibrator.Progress;
            s.calibrationQuality = Calibrator.Quality;
            var tp = tableAnchor.position;
            s.tableX = tp.x; s.tableY = tp.y; s.tableZ = tp.z; s.tableYaw = tableAnchor.eulerAngles.y;
            if (lab != null)
            {
                s.lab.kind = lab.Kind; s.lab.title = lab.Title; s.lab.step = lab.Step; s.lab.prompt = lab.Prompt;
                s.lab.successes = lab.Successes; s.lab.misses = lab.Misses; s.lab.goal = lab.Goal; s.lab.seconds = lab.Seconds;
            }
            s.lab.surfaceShift = Refiner.TotalShift;
            if (lab is PhysicalLab physical) s.lab.slips = physical.Slips;
            s.lab.equipment = lab is EquipmentLab ? labEquipment : null;
            s.task = TaskState; s.taskKind = TaskKind; s.taskSeconds = TaskKind == "bubbles" && bubbles ? bubbles.Elapsed : TaskSeconds; s.touches = Touches;
            if (bubbles) FillBubble(s.bubble);
            FillAssist(s);
            if (Hands != null) { s.leftTracked = Hands.TryGetPalm(Side.Left, out _); s.rightTracked = Hands.TryGetPalm(Side.Right, out _); }
            s.fps = fps;
            s.battery = SystemInfo.batteryLevel;
            s.instruction = display ? display.CurrentInstruction : "";
            s.view = View;
            s.viewStatus = View == "headset" ? RemoteControl.HeadsetCapture.Status : "";
            s.calibrationSource = Calibrator.Source;
            s.calibrationError = Calibrator.Error;
            var vs = tableVisual ? tableVisual.transform.localScale : Vector3.one;
            s.tableWidth = vs.x * DefaultTableSize.x; s.tableDepth = vs.z * DefaultTableSize.y;
            s.grab = grab;
            s.grabsLeft = Grabbers[0].Grabs; s.grabsRight = Grabbers[1].Grabs;
            s.heldLeft = Grabbers[0].Held ? IdOf(Grabbers[0].Held) : 0;
            s.heldRight = Grabbers[1].Held ? IdOf(Grabbers[1].Held) : 0;
            s.physics = physics;
            var list = new List<ObjectState>();
            foreach (var kv in objects)
            {
                if (!kv.Value) continue;
                var lp = tableAnchor.InverseTransformPoint(kv.Value.position);
                list.Add(new ObjectState { id = kv.Key, kind = objectKinds[kv.Key], x = lp.x, y = lp.y, z = lp.z });
            }
            s.objects = list.ToArray();
            var items = new List<ItemState>();
            if (lab != null && lab.State != "idle")
                foreach (var it in lab.Items)
                {
                    var at = it.get();
                    if (float.IsNaN(at.x)) continue;
                    items.Add(new ItemState { id = it.id, kind = it.kind, label = it.label, x = at.x, z = at.z, w = it.size.x, d = it.size.y });
                }
            s.items = items.ToArray();
        }
    }
}
