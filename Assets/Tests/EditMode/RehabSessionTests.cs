using System.Collections.Generic;
using Formosa.MR.AdaptiveBubble;
using Formosa.MR.HandPhysics;
using Formosa.MR.Rehabilitation;
using Formosa.MR.RemoteControl;
using NUnit.Framework;
using UnityEngine;

public class RehabSessionTests
{
    internal class FakeScene : IRehabScene
    {
        public bool IsCalibrated { get; set; }
        public string TaskState { get; set; } = "idle";
        public bool ControllerConnected; public string LastInstruction; public PhysicsParams Physics;
        public void StartCalibration(string mode) { }
        public void AdjustCalibration(float dx, float dy, float dz, float yawDeg) { }
        public bool ConfirmCalibration(out string error) { error = null; IsCalibrated = true; return true; }
        public void CancelCalibration() { }
        public void ResetScene() { }
        public int SpawnObject(string kind, float x, float z) => kind == "cube" ? 1 : -1;
        public bool RemoveObject(int id) => id == 1;
        public PhysicsParams ApplyPhysics(PhysicsParams p) { Physics = p; return p; }
        public void ShowInstruction(string text, float seconds) { LastInstruction = text; }
        public void ClearInstruction() { LastInstruction = null; }
        public string Kind = ""; public SubjectInfo Subj; public BubbleSettings Bubble; public int[] Forbidden; public int Next = -1; public bool QReset;
        public bool StartTask(string kind, out string error) { error = null; Kind = kind; TaskState = "running"; return true; }
        public int LabReps; public string LabSide, LabMode;
        public int MovedItem; public bool MoveItem(int id, float x, float z) { MovedItem = id; return id == 1; }
        public void ConfigureLab(int reps, string side, string mode) { LabReps = reps; LabSide = side; LabMode = mode; }
        public Formosa.MR.Labs.EquipmentSettings Equipment;
        public void ConfigureEquipment(Formosa.MR.Labs.EquipmentSettings s) => Equipment = s;
        public void SetSubject(SubjectInfo s) => Subj = s;
        public BubbleSettings ApplyBubbleSettings(BubbleSettings b, out string error) { error = TaskState != "idle" ? "task_active" : null; if (error == null) Bubble = b.Clamped(); return Bubble; }
        public void SetBubbleForbidden(int[] cells) => Forbidden = cells;
        public bool ForceNextBubble(int cell) { Next = cell; return cell >= 0; }
        public void ResetBubbleLearning() => QReset = true;
        public (int id, float x, float z) Moved; public PlacedItem[] Targets; public string Order; public string Saved;
        public bool MoveObject(int id, float x, float z) { Moved = (id, x, z); return id == 1; }
        public bool Highlight(string what, int id, float seconds) => what == "target" || what == "";
        public void SetTargets(PlacedItem[] p, string order) { Targets = p; Order = order; }
        public bool StartReachMeasure(string hand, out string error) { error = null; return true; }
        public TrunkSettings ApplyTrunk(TrunkSettings t) => t;
        public bool SetTrunkBaseline() => IsCalibrated;
        public bool SaveLayout(string name, out string error) { error = null; Saved = name; return true; }
        public bool LoadLayout(string name, out string error) { error = name == Saved ? null : "no_such_layout"; return error == null; }
        public bool DeleteLayout(string name) => name == Saved;
        public void PauseTask() => TaskState = "paused";
        public void ResumeTask() => TaskState = "running";
        public void StopTask() => TaskState = "idle";
        public void SetControllerConnected(bool c) => ControllerConnected = c;
        public GrabParams Grab; public string View = "off";
        public GrabParams ApplyGrab(GrabParams g) { Grab = g; return g; }
        public bool SetView(string source, out string error) { error = source == "headset" ? "headset_view_unsupported" : null; if (error == null) View = source; return error == null; }
        public void FillState(StateMessage s) { s.task = TaskState; }
    }

    class MemLog : ISessionLog
    {
        public readonly List<string> Events = new List<string>();
        public void Begin(SubjectInfo s) => Events.Add("begin:" + s.subjectId);
        public void Write(string evt, string json) => Events.Add(evt);
    }

    FakeScene scene; MemLog log; RehabSession session; float now;
    readonly Dictionary<int, List<string>> sent = new Dictionary<int, List<string>>();

    [SetUp] public void SetUp()
    {
        scene = new FakeScene(); log = new MemLog(); sent.Clear(); now = 0;
        session = new RehabSession(scene, log, (id, json) => { if (!sent.ContainsKey(id)) sent[id] = new List<string>(); sent[id].Add(json); }, "482913");
        session.Clock = () => now;
    }

    string Last(int id) => sent[id][sent[id].Count - 1];
    T LastAs<T>(int id) => JsonUtility.FromJson<T>(Last(id));
    void Cmd(int id, string json) => session.OnText(id, json);
    void Pair(int id) { session.OnOpened(id); Cmd(id, "{\"type\":\"pair\",\"code\":\"482913\"}"); }
    const string Subject = "{\"type\":\"subject.set\",\"subject\":{\"subjectId\":\"S001\",\"sex\":\"female\",\"age\":63,\"affectedSide\":\"left\"}}";

    [Test]
    public void Unpaired_GetsNoStateAndCannotCommand()
    {
        session.OnOpened(1);
        Assert.AreEqual("unpaired", LastAs<HelloMessage>(1).role);
        Assert.IsNull(session.StateFor(1));
        Cmd(1, "{\"id\":\"a\",\"type\":\"task.start\"}");
        var ack = LastAs<AckMessage>(1);
        Assert.IsFalse(ack.ok); Assert.AreEqual("not_paired", ack.error); Assert.AreEqual("a", ack.id);
    }

    [Test]
    public void CorrectCode_GrantsControl_AndLaterPairTakesOver()
    {
        Pair(1);
        Assert.AreEqual("controller", LastAs<HelloMessage>(1).role);
        Assert.IsTrue(scene.ControllerConnected);
        Pair(2);
        Assert.AreEqual(2, session.Controller);
        var bumped = LastAs<HelloMessage>(1);
        Assert.AreEqual("viewer", bumped.role); Assert.AreEqual("taken_over", bumped.reason);
        Assert.IsNotNull(session.StateFor(1), "viewer still sees state");
        Cmd(1, "{\"type\":\"scene.reset\"}");
        Assert.AreEqual("not_controller", LastAs<AckMessage>(1).error);
    }

    [Test]
    public void WrongCodes_LockPairingForThirtySeconds()
    {
        session.OnOpened(1);
        for (int i = 0; i < RehabSession.MaxFailedAttempts; i++) Cmd(1, "{\"type\":\"pair\",\"code\":\"000000\"}");
        Cmd(1, "{\"type\":\"pair\",\"code\":\"482913\"}");
        Assert.AreEqual("locked", LastAs<HelloMessage>(1).reason);
        now = 31;
        Cmd(1, "{\"type\":\"pair\",\"code\":\"482913\"}");
        Assert.AreEqual("controller", LastAs<HelloMessage>(1).role);
    }

    [Test]
    public void StandingEquipmentRequiresExplicitSupportConfirmation()
    {
        Pair(1); Cmd(1, Subject); scene.IsCalibrated = true;
        Cmd(1, "{\"type\":\"task.start\",\"taskKind\":\"equipment\",\"mode\":\"stand\"}");
        Assert.AreEqual("support_required", LastAs<AckMessage>(1).error);
        Cmd(1, "{\"type\":\"task.start\",\"taskKind\":\"equipment\",\"mode\":\"stand\",\"supportConfirmed\":true}");
        Assert.IsTrue(LastAs<AckMessage>(1).ok);
        Assert.AreEqual("equipment", scene.Kind);
    }

    [Test]
    public void TaskStart_NeedsOnlyCalibration_SubjectIsOptional()
    {
        Pair(1);
        Cmd(1, "{\"type\":\"task.start\"}");
        Assert.AreEqual("calibration_required", LastAs<AckMessage>(1).error);
        Cmd(1, "{\"type\":\"calibration.start\",\"mode\":\"one_hand\"}");
        Cmd(1, "{\"type\":\"calibration.confirm\"}");
        Cmd(1, "{\"type\":\"task.start\"}");
        Assert.IsTrue(LastAs<AckMessage>(1).ok, "no subject needed");
        Assert.AreEqual("running", scene.TaskState);
        Cmd(1, "{\"type\":\"task.stop\"}");
        Cmd(1, Subject);
        Assert.IsTrue(LastAs<AckMessage>(1).ok);
        Assert.AreEqual("S001", session.Subject.subjectId);
        Assert.AreEqual(63, session.Subject.age);
        Cmd(1, "{\"type\":\"task.start\"}");
        Assert.IsTrue(LastAs<AckMessage>(1).ok);
        CollectionAssert.IsSubsetOf(new[] { "begin:S001", "task.start" }, log.Events);
        Cmd(1, "{\"type\":\"item.move\",\"objectId\":1,\"x\":0.1,\"z\":0.05}");
        Assert.IsTrue(LastAs<AckMessage>(1).ok);
        Assert.AreEqual(1, scene.MovedItem);
        Cmd(1, "{\"type\":\"item.move\",\"objectId\":9}");
        Assert.AreEqual("no_such_object", LastAs<AckMessage>(1).error);
    }

    [Test]
    public void SubjectValidation()
    {
        Pair(1);
        Cmd(1, "{\"type\":\"subject.set\",\"subject\":{\"subjectId\":\"  \",\"sex\":\"male\",\"age\":50}}");
        Assert.AreEqual("subject_id_required", LastAs<AckMessage>(1).error);
        Cmd(1, "{\"type\":\"subject.set\",\"subject\":{\"subjectId\":\"../x\",\"sex\":\"male\",\"age\":50}}");
        Assert.AreEqual("subject_id_invalid", LastAs<AckMessage>(1).error);
        Cmd(1, "{\"type\":\"subject.set\",\"subject\":{\"subjectId\":\"S2\",\"sex\":\"male\",\"age\":150}}");
        Assert.AreEqual("age_invalid", LastAs<AckMessage>(1).error);
    }

    [Test]
    public void LosingController_PausesRunningTask()
    {
        Pair(1); Cmd(1, Subject); scene.IsCalibrated = true;
        Cmd(1, "{\"type\":\"task.start\"}");
        session.OnClosed(1);
        Assert.AreEqual("paused", scene.TaskState);
        Assert.IsFalse(scene.ControllerConnected);
        Assert.AreEqual(-1, session.Controller);
        Assert.Contains("task.pause", log.Events);
    }

    [Test]
    public void PhysicsUpdate_IsClampedAndEchoed()
    {
        Pair(1);
        Cmd(1, "{\"id\":\"p\",\"type\":\"physics.update\",\"physics\":{\"gravityScale\":9,\"mass\":0.001,\"friction\":0.5,\"bounciness\":0.2,\"damping\":1,\"objectScale\":1,\"targetRadius\":0.06}}");
        var ack = LastAs<AckMessage>(1);
        Assert.IsTrue(ack.ok);
        Assert.AreEqual(2f, ack.physics.gravityScale);
        Assert.AreEqual(0.05f, ack.physics.mass, 1e-6);
        Assert.AreEqual(2f, scene.Physics.gravityScale);
    }

    [Test]
    public void BadJsonAndUnknownCommands_AreRejected()
    {
        Pair(1);
        Cmd(1, "not json");
        Assert.AreEqual("bad_json", LastAs<AckMessage>(1).error);
        Cmd(1, "{\"type\":\"launch.rocket\"}");
        Assert.AreEqual("unknown_command", LastAs<AckMessage>(1).error);
        Cmd(1, "{\"type\":\"instruction.show\",\"text\":\"\"}");
        Assert.AreEqual("text_length", LastAs<AckMessage>(1).error);
        Cmd(1, "{\"type\":\"instruction.show\",\"text\":\"請慢慢伸手\"}");
        Assert.AreEqual("請慢慢伸手", scene.LastInstruction);
    }

    [Test]
    public void InteractionUpdate_IsClampedAndEchoed()
    {
        Pair(1);
        Cmd(1, "{\"type\":\"interaction.update\",\"grab\":{\"allowPinch\":false,\"allowGrip\":false,\"pinchThreshold\":0.01,\"gripThreshold\":0.5,\"releaseRatio\":0.6,\"grabRadius\":1,\"assist\":true}}");
        var ack = LastAs<AckMessage>(1);
        Assert.IsTrue(ack.ok);
        Assert.IsTrue(ack.grab.allowGrip, "at least one grab type stays on");
        Assert.AreEqual(0.2f, ack.grab.pinchThreshold, 1e-6);
        Assert.AreEqual(0.12f, ack.grab.grabRadius, 1e-6);
        Assert.IsTrue(scene.Grab.assist);
    }

    [Test]
    public void ViewSet_ValidatesSourceAndReportsUnsupported()
    {
        Pair(1);
        Cmd(1, "{\"type\":\"view.set\",\"source\":\"webcam\"}");
        Assert.AreEqual("bad_source", LastAs<AckMessage>(1).error);
        Cmd(1, "{\"type\":\"view.set\",\"source\":\"headset\"}");
        Assert.AreEqual("headset_view_unsupported", LastAs<AckMessage>(1).error);
        Cmd(1, "{\"type\":\"view.set\",\"source\":\"virtual\"}");
        Assert.IsTrue(LastAs<AckMessage>(1).ok);
        Assert.AreEqual("virtual", scene.View);
        Cmd(1, "{\"type\":\"calibration.start\",\"mode\":\"auto\"}");
        Assert.IsTrue(LastAs<AckMessage>(1).ok);
    }

    [Test]
    public void BubbleCommands_ReachTheScene()
    {
        Pair(1); Cmd(1, Subject); scene.IsCalibrated = true;
        Assert.AreEqual("S001", scene.Subj.subjectId, "subject forwarded so Q-tables are per subject");
        Cmd(1, "{\"type\":\"bubble.settings\",\"bubble\":{\"layout\":\"wall\",\"grid\":\"paper\",\"policy\":\"rule\",\"diameter\":5,\"count\":30}}");
        var ack = LastAs<AckMessage>(1);
        Assert.IsTrue(ack.ok);
        Assert.AreEqual("wall", ack.bubble.layout);
        Assert.AreEqual(0.2f, ack.bubble.diameter, 1e-6, "clamped");
        Cmd(1, "{\"type\":\"bubble.cells\",\"cells\":[3,4,5]}");
        CollectionAssert.AreEqual(new[] { 3, 4, 5 }, scene.Forbidden);
        Cmd(1, "{\"type\":\"bubble.next\",\"cell\":7}");
        Assert.AreEqual(7, scene.Next);
        Cmd(1, "{\"type\":\"task.start\",\"taskKind\":\"bubbles\"}");
        Assert.IsTrue(LastAs<AckMessage>(1).ok);
        Assert.AreEqual("bubbles", scene.Kind);
        Cmd(1, "{\"type\":\"bubble.reset_q\"}");
        Assert.AreEqual("task_active", LastAs<AckMessage>(1).error);
        Cmd(1, "{\"type\":\"task.start\",\"taskKind\":\"darts\"}");
        Assert.AreEqual("task_active", LastAs<AckMessage>(1).error);
    }

    [Test]
    public void PlacementCommands_ReachTheScene()
    {
        Pair(1);
        Cmd(1, "{\"type\":\"object.move\",\"objectId\":1,\"x\":5,\"z\":0.2}");
        Assert.IsTrue(LastAs<AckMessage>(1).ok);
        Assert.AreEqual(1f, scene.Moved.x, 1e-6, "clamped to the table frame range");
        Cmd(1, "{\"type\":\"object.move\",\"objectId\":9,\"x\":0,\"z\":0}");
        Assert.AreEqual("no_such_object", LastAs<AckMessage>(1).error);
        Cmd(1, "{\"type\":\"targets.set\",\"order\":\"random\",\"points\":[{\"x\":0.1,\"z\":0.2},{\"x\":-0.2,\"z\":0.1}]}");
        Assert.AreEqual(2, scene.Targets.Length); Assert.AreEqual("random", scene.Order);
        Cmd(1, "{\"type\":\"object.highlight\",\"target\":\"target\"}");
        Assert.IsTrue(LastAs<AckMessage>(1).ok);
        Cmd(1, "{\"type\":\"layout.save\",\"name\":\"../x\"}");
        Assert.AreEqual("bad_name", LastAs<AckMessage>(1).error);
        Cmd(1, "{\"type\":\"layout.save\",\"name\":\"患側遠距\"}");
        Assert.IsTrue(LastAs<AckMessage>(1).ok);
        Cmd(1, "{\"type\":\"layout.load\",\"name\":\"患側遠距\"}");
        Assert.IsTrue(LastAs<AckMessage>(1).ok);
        Cmd(1, "{\"type\":\"trunk.baseline\"}");
        Assert.AreEqual("calibration_required", LastAs<AckMessage>(1).error);
    }
}
