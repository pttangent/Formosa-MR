using System.Linq;
using Formosa.MR.HandTracking;
using Formosa.MR.InputSimulation;
using Formosa.MR.Rehabilitation;
using Formosa.MR.RemoteControl;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public class TableCalibratorTests
{
    static readonly Pose Head = new Pose(new Vector3(0, 1.2f, 0), Quaternion.identity);

    [Test]
    public void BothHands_SteadyPalms_FitTableUnderHands()
    {
        var hands = new SimulatedHandSource();
        var cal = new TableCalibrator();
        cal.Begin("both_hands", Head);
        hands.Set(Side.Left, new Vector3(-0.2f, 0.775f, 0.35f));
        cal.Tick(hands, 0.1f);
        Assert.AreEqual("waiting_for_hands", cal.Stage, "one hand is not enough in both_hands mode");
        hands.Set(Side.Right, new Vector3(0.2f, 0.775f, 0.35f));
        for (int i = 0; i < 25; i++) cal.Tick(hands, 0.1f);
        Assert.AreEqual("review", cal.Stage);
        Assert.AreEqual(0.75f, cal.Result.position.y, 1e-4);
        Assert.AreEqual(0f, cal.Result.position.x, 1e-4);
        Assert.AreEqual(0.35f + TableCalibrator.TableDepthOffset, cal.Result.position.z, 1e-4);
        Assert.Greater(Vector3.Dot(cal.Result.forward, Vector3.forward), 0.99f, "table +z points away from the patient");
        Assert.Greater(cal.Quality, 0.9f);
    }

    [Test]
    public void RotatedHands_SetTableYaw()
    {
        var hands = new SimulatedHandSource();
        var cal = new TableCalibrator();
        cal.Begin("both_hands", Head);
        var rot = Quaternion.Euler(0, 30, 0);
        hands.Set(Side.Left, rot * new Vector3(-0.2f, 0, 0.35f) + Vector3.up * 0.8f);
        hands.Set(Side.Right, rot * new Vector3(0.2f, 0, 0.35f) + Vector3.up * 0.8f);
        for (int i = 0; i < 25; i++) cal.Tick(hands, 0.1f);
        Assert.AreEqual(30f, cal.Result.rotation.eulerAngles.y, 0.5f);
    }

    [Test]
    public void MovingHands_RestartSampling()
    {
        var hands = new SimulatedHandSource();
        var cal = new TableCalibrator();
        cal.Begin("one_hand", Head);
        for (int i = 0; i < 15; i++)
        {
            hands.Set(Side.Right, new Vector3(0.1f + (i % 2) * 0.05f, 0.8f, 0.4f));
            cal.Tick(hands, 0.1f);
        }
        Assert.AreNotEqual("review", cal.Stage);
        Assert.Less(cal.Progress, 0.2f);
        hands.Lose(Side.Right);
        cal.Tick(hands, 0.1f);
        Assert.AreEqual("waiting_for_hands", cal.Stage);
    }

    [Test]
    public void OneHand_UsesWhicheverHandIsDown()
    {
        var hands = new SimulatedHandSource();
        var cal = new TableCalibrator();
        cal.Begin("one_hand", Head);
        hands.Set(Side.Left, new Vector3(-0.1f, 0.7f, 0.3f));
        for (int i = 0; i < 25; i++) cal.Tick(hands, 0.1f);
        Assert.AreEqual("review", cal.Stage);
        Assert.AreEqual(0.7f - TableCalibrator.PalmThickness, cal.Result.position.y, 1e-4);
        cal.Confirm();
        Assert.AreEqual("done", cal.Stage);
    }

    [Test]
    public void Manual_GoesStraightToReview()
    {
        var cal = new TableCalibrator();
        cal.Begin("manual", Head);
        Assert.AreEqual("review", cal.Stage);
        Assert.AreEqual(0.75f, cal.Result.position.y, 1e-4);
    }
}

public class RehabSceneControllerTests
{
    GameObject root; RehabSceneController ctrl; SimulatedHandSource hands; Vector3 gravity;

    [SetUp] public void SetUp()
    {
        gravity = Physics.gravity;
        root = new GameObject("test");
        ctrl = root.AddComponent<RehabSceneController>();
        ctrl.tableAnchor = new GameObject("table").transform; ctrl.tableAnchor.SetParent(root.transform);
        ctrl.tableVisual = new GameObject("visual"); ctrl.tableVisual.transform.SetParent(ctrl.tableAnchor);
        ctrl.objectsRoot = new GameObject("objects").transform; ctrl.objectsRoot.SetParent(root.transform);
        var target = GameObject.CreatePrimitive(PrimitiveType.Cylinder); target.transform.SetParent(root.transform);
        ctrl.target = target.transform;
        ctrl.head = new GameObject("head").transform; ctrl.head.SetParent(root.transform);
        ctrl.head.position = new Vector3(0, 1.2f, 0);
        hands = new SimulatedHandSource();
        ctrl.Hands = hands;
        ctrl.Init();
    }

    [TearDown] public void TearDown() { Object.DestroyImmediate(root); Physics.gravity = gravity; }

    [Test]
    public void Objects_NeedATable_ThenSpawnInTableCoordinates()
    {
        Assert.AreEqual(-1, ctrl.SpawnObject("cube", 0, 0), "no table yet");
        ctrl.StartCalibration("manual");
        Assert.IsTrue(ctrl.ConfirmCalibration(out _));
        Assert.IsTrue(ctrl.IsCalibrated);
        int id = ctrl.SpawnObject("sphere", 0.1f, -0.05f);
        Assert.Greater(id, 0);
        Assert.AreEqual(-1, ctrl.SpawnObject("piano", 0, 0));
        var s = new StateMessage(); ctrl.FillState(s);
        Assert.AreEqual("done", s.calibration);
        Assert.AreEqual(1, s.objects.Length);
        Assert.AreEqual(0.1f, s.objects[0].x, 1e-3);
        Assert.AreEqual(-0.05f, s.objects[0].z, 1e-3);
        Assert.IsTrue(ctrl.RemoveObject(id));
        Assert.IsFalse(ctrl.RemoveObject(id));
    }

    [Test]
    public void Physics_AppliesToObjectsAndGravity()
    {
        ctrl.StartCalibration("manual"); ctrl.ConfirmCalibration(out _);
        ctrl.SpawnObject("cube", 0, 0);
        var applied = ctrl.ApplyPhysics(new PhysicsParams { gravityScale = 0.5f, mass = 1.5f, damping = 3f, friction = 0.2f, objectScale = 1, targetRadius = 0.08f });
        Assert.AreEqual(-9.81f * 0.5f, Physics.gravity.y, 1e-3);
        var rb = ctrl.objectsRoot.GetComponentInChildren<Rigidbody>();
        Assert.AreEqual(1.5f, rb.mass, 1e-4);
        Assert.AreEqual(3f, rb.linearDamping, 1e-4);
        Assert.AreEqual(0.08f, applied.targetRadius, 1e-4);
    }

    [TestCase(0)]
    [TestCase(8)]
    public void ConfirmedHeightIgnoresFingertipsAndLateScans(int offset)
    {
        void Scan()
        {
            ctrl.Calibrator.Begin("auto",new Pose(ctrl.head.position,Quaternion.identity));
            ctrl.OnDetected(new TableDetection.Result{ pose=new Pose(new Vector3(0,.75f,.45f),Quaternion.identity),
                size=new Vector2(.9f,.6f),source="scene",quality=1 },null);
        }
        void RestHand()
        {
            hands.Set(Side.Left,new HandSample {palm=ctrl.tableAnchor.TransformPoint(0,.045f,0),
                indexTip=ctrl.tableAnchor.TransformPoint(.05f,.028f,0)});
            for(int i=0;i<SurfaceRefiner.Window+4;i++) ctrl.RefineSurface(.02f);
        }
        Scan();
        RestHand();
        Assert.AreEqual(.77f,ctrl.tableAnchor.position.y,.0001f);
        if(offset!=0) ctrl.SetHeightOffset(offset);
        Assert.IsTrue(ctrl.ConfirmCalibration(out _));
        var saved=ctrl.tableAnchor.position;
        RestHand();
        ctrl.StartTask();
        RestHand();
        ctrl.PauseTask();
        RestHand();
        ctrl.ResumeTask();
        RestHand();
        ctrl.StopTask();
        RestHand();
        Assert.AreEqual(saved,ctrl.tableAnchor.position);
        Scan();
        RestHand();
        ctrl.CancelCalibration();
        ctrl.OnDetected(new TableDetection.Result{pose=new Pose(Vector3.zero,Quaternion.identity)},null);
        RestHand();
        Assert.AreEqual(saved,ctrl.tableAnchor.position);
        ctrl.SetHeightOffset(0);
        RestHand();
        Assert.AreEqual(.77f,ctrl.tableAnchor.position.y,.0001f);
    }

    [Test]
    public void TouchTask_CountsPalmOnTarget()
    {
        ctrl.StartCalibration("manual"); ctrl.ConfirmCalibration(out _);
        ctrl.StartTask();
        Assert.AreEqual("running", ctrl.TaskState);
        hands.Set(Side.Left, ctrl.target.position + Vector3.up * 0.2f);   // hovering high: no touch
        ctrl.TickTask(0.1f);
        Assert.AreEqual(0, ctrl.Touches);
        var first = ctrl.target.position;
        hands.Set(Side.Left, first + Vector3.up * 0.03f);
        ctrl.TickTask(0.1f);
        Assert.AreEqual(1, ctrl.Touches);
        Assert.Greater(Vector3.Distance(first, ctrl.target.position), 0.05f, "target moves after a touch");
        ctrl.PauseTask();
        hands.Set(Side.Left, ctrl.target.position);
        ctrl.TickTask(0.1f);
        Assert.AreEqual(1, ctrl.Touches, "paused task does not count");
        ctrl.StopTask();
        Assert.AreEqual("idle", ctrl.TaskState);
    }
}

public class MRRehabilitationSceneTests
{
    const string ScenePath = "Assets/Scenes/MRRehabilitation.unity";   // RehabSceneBuilder.ScenePath

    [Test]
    public void Scene_IsFirstInBuild_AndFullyWired()
    {
        Assert.AreEqual(ScenePath, EditorBuildSettings.scenes.First(s => s.enabled).path);
        EditorSceneManager.OpenScene(ScenePath);
        var ctrl = Object.FindFirstObjectByType<RehabSceneController>();
        var host = Object.FindFirstObjectByType<SessionHost>();
        Assert.IsNotNull(ctrl); Assert.IsNotNull(host);
        Assert.IsNotNull(ctrl.tableAnchor); Assert.IsNotNull(ctrl.tableVisual); Assert.IsNotNull(ctrl.target);
        Assert.IsNotNull(ctrl.head); Assert.IsNotNull(ctrl.display); Assert.IsNotNull(ctrl.handSourceBehaviour);
        Assert.AreSame(ctrl, host.scene);
        Assert.IsNotNull(host.previewCamera);
        Assert.IsTrue(Object.FindFirstObjectByType<OVRManager>().isInsightPassthroughEnabled);
        Assert.IsNotNull(Object.FindFirstObjectByType<OVRPassthroughLayer>());
        var src = (OvrHandSource)ctrl.handSourceBehaviour;
        Assert.IsNotNull(src.leftSkeleton); Assert.IsNotNull(src.rightSkeleton);
        var menu = Object.FindFirstObjectByType<StartMenu>();
        Assert.IsNotNull(menu, "start menu (直接開始 / 連結治療師)"); Assert.AreSame(host, menu.host); Assert.AreSame(ctrl, menu.scene);
        CollectionAssert.IsSubsetOf(new[] { "local", "connect", "cancel", "task:physics", "task:mechanical", "task:assembly", "task:tabletop", "task:bubbles", "cal_ok" }, menu.buttons.ConvertAll(b => b.action));
        Assert.IsNotNull(ctrl.detector, "auto table detection wired");
        Assert.IsNotNull(ctrl.bubbles, "Adaptive Bubble Lab wired");
        Assert.IsNotNull(ctrl.bubbles.bubbleMaterial);
        Assert.AreSame(ctrl.tableAnchor, ctrl.bubbles.table);
        Assert.IsNotNull(ctrl.detector.raycaster);
        Assert.IsNotNull(Object.FindFirstObjectByType<Meta.XR.MRUtilityKit.MRUK>(), "MRUK loads the scene model");
    }

    [Test]
    public void ControlWebPage_IsBundled()
    {
        var page = Resources.Load<TextAsset>("ControlWeb/index");
        Assert.IsNotNull(page);
        StringAssert.Contains("subject.set", page.text);
        StringAssert.Contains("/ws", page.text);
    }
}
