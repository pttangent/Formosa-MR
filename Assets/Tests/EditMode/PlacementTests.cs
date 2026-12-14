using System.IO;
using Formosa.MR.HandTracking;
using Formosa.MR.InputSimulation;
using Formosa.MR.Rehabilitation;
using Formosa.MR.RemoteControl;
using NUnit.Framework;
using UnityEngine;

public class PlacementMathTests
{
    static readonly Vector2 Origin = new Vector2(0, -0.45f);   // patient sits at the front edge
    static readonly Vector2 Table = new Vector2(1.2f, 0.9f);

    [Test]
    public void Generate_AffectedSide_IsOnThatSide_AtThePercentOfReach()
    {
        var reach = new float[Placement.Sectors]; for (int i = 0; i < reach.Length; i++) reach[i] = 0.5f;
        foreach (var affected in new[] { "left", "right" })
        {
            var pts = Placement.Generate(Origin, reach, 0.5f, "affected", affected, 0.8f, 5, Table, 1);
            Assert.AreEqual(5, pts.Count);
            foreach (var p in pts)
            {
                Assert.AreEqual(affected == "left" ? -1f : 1f, Mathf.Sign(p.x), $"{affected}: {p}");
                Assert.AreEqual(0.4f, (p - Origin).magnitude, 0.02f, "80% of a 50 cm reach");
            }
        }
    }

    [Test]
    public void Generate_CrossMidline_GoesToTheOtherSide_AndStaysOnTable()
    {
        var reach = new float[Placement.Sectors]; for (int i = 0; i < reach.Length; i++) reach[i] = 0.9f;
        var pts = Placement.Generate(Origin, reach, 0.5f, "cross", "right", 1.1f, 4, Table, 2);
        foreach (var p in pts)
        {
            Assert.Less(p.x, 0f, "right-affected patient reaches across to the left");
            Assert.That(p.x, Is.InRange(-0.55f, 0.55f)); Assert.That(p.y, Is.InRange(-0.4f, 0.4f));
        }
    }

    [Test]
    public void Envelope_RecordsMaxPerDirection_AndInterpolates()
    {
        var env = new ReachEnvelope(); env.Begin(Origin);
        env.Add(Origin + new Vector2(0, 0.3f)); env.Add(Origin + new Vector2(0, 0.5f)); env.Add(Origin + new Vector2(0, 0.4f));
        env.Add(Origin + new Vector2(0.45f, 0));   // straight right
        env.Add(Origin + new Vector2(0, -0.3f));   // behind: ignored
        Assert.AreEqual(0.5f, env.sectors[Placement.SectorOf(new Vector2(0, 1))], 1e-5);
        Assert.AreEqual(0.45f, env.sectors[Placement.Sectors - 1], 1e-5);
        Assert.AreEqual(0.5f, env.Max, 1e-5);
        Assert.AreEqual(0.5f, Placement.ReachAt(env.sectors, 0), 1e-5);
        Assert.AreEqual(0.45f, Placement.ReachAt(env.sectors, 90), 1e-5);
    }

    [Test]
    public void TrunkMonitor_HysteresisAndEvents()
    {
        var t = new TrunkMonitor { threshold = 0.06f };
        t.Update(new Vector2(0, 0.2f));
        Assert.IsFalse(t.Over, "no baseline yet");
        t.SetBaseline(new Vector2(0, -0.5f));
        t.Update(new Vector2(0, -0.45f)); Assert.IsFalse(t.Over);
        t.Update(new Vector2(0, -0.43f)); Assert.IsTrue(t.Over); Assert.AreEqual(1, t.Events);
        t.Update(new Vector2(0, -0.452f)); Assert.IsTrue(t.Over, "4.8 cm is still above 70% of 6 cm");
        t.Update(new Vector2(0, -0.47f)); Assert.IsFalse(t.Over);
        t.Update(new Vector2(0.08f, -0.5f)); Assert.IsTrue(t.Over); Assert.AreEqual(2, t.Events, "sideways lean counts too");
        Assert.AreEqual(0.08f, t.Offset.x, 1e-5);
    }
}

public class TherapistAssistSceneTests
{
    GameObject root; RehabSceneController ctrl; SimulatedHandSource hands; Vector3 gravity; string dir;

    [SetUp] public void SetUp()
    {
        gravity = Physics.gravity;
        root = new GameObject("test");
        ctrl = root.AddComponent<RehabSceneController>();
        ctrl.tableAnchor = new GameObject("table").transform; ctrl.tableAnchor.SetParent(root.transform);
        ctrl.tableVisual = new GameObject("visual"); ctrl.tableVisual.transform.SetParent(ctrl.tableAnchor);
        ctrl.objectsRoot = new GameObject("objects").transform; ctrl.objectsRoot.SetParent(root.transform);
        ctrl.target = GameObject.CreatePrimitive(PrimitiveType.Cylinder).transform; ctrl.target.SetParent(root.transform);
        ctrl.head = new GameObject("head").transform; ctrl.head.SetParent(root.transform); ctrl.head.position = new Vector3(0, 1.2f, 0);
        hands = new SimulatedHandSource(); ctrl.Hands = hands;
        dir = Path.Combine(Path.GetTempPath(), "formosa-layouts-" + System.Guid.NewGuid().ToString("N"));
        ctrl.LayoutDirectory = dir;
        ctrl.Init();
        ctrl.StartCalibration("manual"); ctrl.ConfirmCalibration(out _);   // table at (0, 0.75, 0.45) facing +z
    }

    [TearDown] public void TearDown() { Object.DestroyImmediate(root); Physics.gravity = gravity; if (Directory.Exists(dir)) Directory.Delete(dir, true); }

    Vector3 TableLocal(Vector3 world) => ctrl.tableAnchor.InverseTransformPoint(world);

    [Test]
    public void TherapistTargets_AreUsedInSequence()
    {
        ctrl.SetTargets(new[] { new PlacedItem { x = 0.2f, z = 0.1f }, new PlacedItem { x = -0.1f, z = 0.15f } }, "sequence");
        ctrl.StartTask();
        Assert.AreEqual(0.2f, TableLocal(ctrl.target.position).x, 1e-4);
        hands.Set(Side.Right, ctrl.target.position + Vector3.up * 0.02f);
        ctrl.TickTask(0.1f);
        Assert.AreEqual(1, ctrl.Touches);
        Assert.AreEqual(-0.1f, TableLocal(ctrl.target.position).x, 1e-4, "second therapist target");
        Assert.AreEqual(0.15f, TableLocal(ctrl.target.position).z, 1e-4);
    }

    [Test]
    public void MoveObject_PutsItOnTheTableWhereTheTherapistDropped()
    {
        int id = ctrl.SpawnObject("cube", 0, 0);
        Assert.IsTrue(ctrl.MoveObject(id, 0.25f, -0.1f));
        var s = new StateMessage(); ctrl.FillState(s);
        Assert.AreEqual(0.25f, s.objects[0].x, 1e-3); Assert.AreEqual(-0.1f, s.objects[0].z, 1e-3);
        Assert.IsFalse(ctrl.MoveObject(99, 0, 0));
    }

    [Test]
    public void StrictShaping_LeaningTouchDoesNotCount()
    {
        ctrl.ApplyTrunk(new TrunkSettings { threshold = 0.05f, cue = true, strict = true });
        ctrl.SetTargets(new[] { new PlacedItem { x = 0, z = 0.1f } }, "sequence");
        ctrl.StartTask();   // baseline = current head
        ctrl.head.position += new Vector3(0, 0, 0.1f);   // patient leans 10 cm forward
        ctrl.TickAssist(1f, 0.02f);
        Assert.IsTrue(ctrl.Trunk.Over);
        hands.Set(Side.Right, ctrl.target.position + Vector3.up * 0.02f);
        ctrl.TickTask(0.1f);
        Assert.AreEqual(0, ctrl.Touches);
        Assert.AreEqual(1, ctrl.CompensatedTouches);
        ctrl.head.position -= new Vector3(0, 0, 0.1f);   // sits back, reaches with the arm
        ctrl.TickAssist(2f, 0.02f);
        ctrl.TickTask(0.1f);
        Assert.AreEqual(1, ctrl.Touches);
        var s = new StateMessage(); ctrl.FillState(s);
        Assert.AreEqual(1, s.trunk.events);
    }

    [Test]
    public void ReachMeasure_BuildsEnvelopeFromTheMeasuredHand()
    {
        Assert.IsTrue(ctrl.StartReachMeasure("right", out _));
        var origin = ctrl.tableAnchor.TransformPoint(new Vector3(0, 0.1f, -0.45f));   // head projected onto the table
        hands.Set(Side.Right, origin + ctrl.tableAnchor.forward * 0.55f);
        ctrl.TickAssist(0.1f, 0.02f);
        hands.Set(Side.Right, origin + ctrl.tableAnchor.right * 0.4f);
        ctrl.TickAssist(0.2f, 0.02f);
        hands.Set(Side.Left, origin + ctrl.tableAnchor.forward * 0.9f);   // other hand ignored
        ctrl.TickAssist(0.3f, 0.02f);
        ctrl.EndReachMeasure();
        var s = new StateMessage(); ctrl.FillState(s);
        Assert.AreEqual(0.55f, Placement.ReachAt(s.reach.sectors, 0), 0.01f);
        Assert.AreEqual(0.4f, Placement.ReachAt(s.reach.sectors, 90), 0.01f);
    }

    [Test]
    public void Layout_SaveAndLoad_RestoresObjectsAndTargets()
    {
        ctrl.SpawnObject("cube", 0.1f, 0.05f); ctrl.SpawnObject("sphere", -0.2f, 0.1f);
        ctrl.SetTargets(new[] { new PlacedItem { x = 0.3f, z = 0.2f } }, "random");
        Assert.IsTrue(ctrl.SaveLayout("右側遠距", out _));
        ctrl.ResetScene(); ctrl.SetTargets(new PlacedItem[0], "sequence");
        Assert.IsTrue(ctrl.LoadLayout("右側遠距", out _));
        var s = new StateMessage(); ctrl.FillState(s);
        Assert.AreEqual(2, s.objects.Length);
        Assert.AreEqual(1, s.targets.Length); Assert.AreEqual("random", s.targetOrder);
        CollectionAssert.Contains(s.layouts, "右側遠距");
        Assert.IsTrue(ctrl.DeleteLayout("右側遠距"));
        Assert.IsFalse(ctrl.LoadLayout("右側遠距", out var err)); Assert.AreEqual("no_such_layout", err);
    }

    [Test]
    public void Highlight_FollowsObject_AndExpires()
    {
        int id = ctrl.SpawnObject("cube", 0.2f, 0);
        Assert.IsTrue(ctrl.Highlight("object", id, 2f));
        var s = new StateMessage(); ctrl.FillState(s);
        Assert.AreEqual("object:" + id, s.highlight);
        ctrl.TickAssist(Time.time + 5f, 0.02f);
        ctrl.FillState(s);
        Assert.AreEqual("", s.highlight);
        Assert.IsFalse(ctrl.Highlight("object", 99, 2f));
    }
}
