using System.Collections.Generic;
using Formosa.MR.HandPhysics;
using Formosa.MR.HandTracking;
using Formosa.MR.InputSimulation;
using Formosa.MR.Rehabilitation;
using NUnit.Framework;
using UnityEngine;

public class HandGrabberTests
{
    GameObject cube; Rigidbody rb; SimulatedHandSource hands; HandGrabber grabber;

    [SetUp] public void SetUp()
    {
        cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cube.transform.position = new Vector3(0, 1, 0.5f);
        cube.transform.localScale = Vector3.one * 0.05f;
        rb = cube.AddComponent<Rigidbody>();
        Physics.SyncTransforms();
        hands = new SimulatedHandSource();
        grabber = new HandGrabber(Side.Right);
    }

    [TearDown] public void TearDown() => Object.DestroyImmediate(cube);

    static HandSample Hand(Vector3 pinchPoint, float pinch, float grip) =>
        new HandSample { palm = pinchPoint - new Vector3(0, 0, 0.06f), rotation = Quaternion.identity, pinchPoint = pinchPoint, pinch = pinch, grip = grip };

    [Test]
    public void Pinch_GrabsNearbyObject_AndReleasesWithHysteresis()
    {
        var p = new GrabParams();
        hands.Set(Side.Right, Hand(cube.transform.position + new Vector3(0.03f, 0, 0), 0.5f, 0));
        grabber.Step(hands, p, 0.02f);
        Assert.IsNull(grabber.Held, "pinch below threshold");
        hands.Set(Side.Right, Hand(cube.transform.position + new Vector3(0.03f, 0, 0), 0.9f, 0));
        grabber.Step(hands, p, 0.02f);
        Assert.AreSame(rb, grabber.Held);
        Assert.AreEqual("pinch", grabber.Mode);
        Assert.IsFalse(rb.useGravity, "held objects float with the hand");

        // hand moves 10 cm up: the body is driven toward it by velocity, not teleported
        hands.Set(Side.Right, Hand(cube.transform.position + new Vector3(0.03f, 0.1f, 0), 0.65f, 0));
        grabber.Step(hands, p, 0.1f);
        Assert.Greater(rb.linearVelocity.y, 0.5f);
        Assert.AreSame(rb, grabber.Held, "0.65 is above the release level 0.7 x 0.9");
        hands.Set(Side.Right, Hand(cube.transform.position, 0.6f, 0));
        grabber.Step(hands, p, 0.02f);
        Assert.IsNull(grabber.Held, "a loosened pinch lets go at once");
        hands.Set(Side.Right, Hand(cube.transform.position + new Vector3(0.03f, 0, 0), 0.9f, 0));
        grabber.Step(hands, p, 0.02f);
        Assert.AreSame(rb, grabber.Held);

        hands.Set(Side.Right, Hand(cube.transform.position, 0.3f, 0));
        grabber.Step(hands, p, 0.02f);
        Assert.IsNull(grabber.Held);
        Assert.IsTrue(rb.useGravity);
        Assert.AreEqual(2, grabber.Grabs);
    }

    [Test]
    public void Grip_UsesPalm_AndAssistWidensReach()
    {
        var p = new GrabParams { allowPinch = false, gripThreshold = 0.6f, grabRadius = 0.04f };
        var palmFar = cube.transform.position + new Vector3(0, 0.08f, 0);   // 5.5 cm from the cube surface
        hands.Set(Side.Right, new HandSample { palm = palmFar, pinchPoint = palmFar, rotation = Quaternion.identity, grip = 0.5f });
        grabber.Step(hands, p, 0.02f);
        Assert.IsNull(grabber.Held, "too far and not closed enough");
        p.assist = true;   // threshold 0.36, radius 8 cm
        grabber.Step(hands, p, 0.02f);
        Assert.AreSame(rb, grabber.Held);
        Assert.AreEqual("grip", grabber.Mode);
    }

    [Test]
    public void LostTracking_ReleasesObject()
    {
        var p = new GrabParams();
        hands.Set(Side.Right, Hand(cube.transform.position, 1f, 0));
        grabber.Step(hands, p, 0.02f);
        Assert.IsNotNull(grabber.Held);
        hands.Lose(Side.Right);
        grabber.Step(hands, p, 0.02f);
        Assert.IsNull(grabber.Held);
    }

    [Test]
    public void FingerMath()
    {
        Assert.AreEqual(0f, HandMath.Curl(0.09f), 1e-4);
        Assert.AreEqual(1f, HandMath.Curl(0.03f), 1e-4);
        Assert.AreEqual(1f, HandMath.Pinch(0.005f), 1e-4);
        Assert.AreEqual(0f, HandMath.Pinch(0.07f), 1e-4);
    }
}

public class TableDetectionTests
{
    static readonly Pose Head = new Pose(new Vector3(0, 1.2f, 0), Quaternion.identity);

    [Test]
    public void SceneTables_PicksTableInFrontAndOrientsAwayFromPatient()
    {
        // MRUK planes: z = up normal, rect in local x/y. Table A is behind, B in front (long side along x).
        var up = Quaternion.LookRotation(Vector3.up, Vector3.forward);   // local y -> world +z
        var tables = new List<TableDetection.SceneTable>
        {
            new TableDetection.SceneTable { pose = new Pose(new Vector3(0, 0.74f, -0.6f), up), size = new Vector2(1.2f, 0.7f) },
            new TableDetection.SceneTable { pose = new Pose(new Vector3(0.1f, 0.73f, 0.7f), up), size = new Vector2(1.2f, 0.7f) },
            new TableDetection.SceneTable { pose = new Pose(new Vector3(0, 0.05f, 0.8f), up), size = new Vector2(1f, 1f) },   // rug-height
        };
        Assert.IsTrue(TableDetection.FromSceneTables(tables, Head, out var r));
        Assert.AreEqual(0.73f, r.pose.position.y, 1e-4);
        Assert.AreEqual(0.7f, r.pose.position.z, 1e-4);
        Assert.Greater(Vector3.Dot(r.pose.forward, Vector3.forward), 0.99f);
        Assert.AreEqual(1.2f, r.size.x, 1e-4, "width across the patient");
        Assert.AreEqual(0.7f, r.size.y, 1e-4, "depth away from the patient");
        Assert.AreEqual("scene", r.source);
    }

    [Test]
    public void SceneTables_RotatedRectSwapsWidthAndDepth()
    {
        // rect x axis points away from the patient
        var rot = Quaternion.LookRotation(Vector3.up, Vector3.right);
        var tables = new List<TableDetection.SceneTable> { new TableDetection.SceneTable { pose = new Pose(new Vector3(0, 0.75f, 0.6f), rot), size = new Vector2(0.6f, 1.4f) } };
        Assert.IsTrue(TableDetection.FromSceneTables(tables, Head, out var r));
        Assert.AreEqual(1.4f, r.size.x, 1e-4);
        Assert.AreEqual(0.6f, r.size.y, 1e-4);
        Assert.Greater(Vector3.Dot(r.pose.forward, Vector3.forward), 0.99f);
    }

    [Test]
    public void DepthHits_FindTableTopAboveTheFloor()
    {
        var pts = new List<Vector3>(); var nrm = new List<Vector3>();
        var rand = new System.Random(3);
        float N() => (float)(rand.NextDouble() - 0.5) * 0.01f;
        for (int i = 0; i < 60; i++) { pts.Add(new Vector3(-0.4f + 0.8f * (i % 10) / 9f, 0.76f + N(), 0.4f + 0.5f * (i / 10) / 5f)); nrm.Add(Vector3.up); }   // table top 80x50
        for (int i = 0; i < 80; i++) { pts.Add(new Vector3((i % 10) * 0.1f - 0.5f, 0.0f, 1.2f)); nrm.Add(Vector3.up); }   // floor (rejected: too low)
        for (int i = 0; i < 30; i++) { pts.Add(new Vector3(0, 0.9f, 1f)); nrm.Add(Vector3.back); }                          // wall-ish, not horizontal
        Assert.IsTrue(TableDetection.FromDepthHits(pts, nrm, Head, out var r));
        Assert.AreEqual(0.76f, r.pose.position.y, 0.01f);
        Assert.AreEqual(0f, r.pose.position.x, 0.05f);
        Assert.AreEqual(0.65f, r.pose.position.z, 0.05f);
        Assert.AreEqual(0.8f, r.size.x, 0.1f);
        Assert.Greater(r.quality, 0.9f);
        Assert.AreEqual("depth", r.source);
    }

    [Test]
    public void DepthHits_TooFewHitsFail()
    {
        var pts = new List<Vector3> { new Vector3(0, 0.75f, 0.5f), new Vector3(0.1f, 0.75f, 0.5f) };
        var nrm = new List<Vector3> { Vector3.up, Vector3.up };
        Assert.IsFalse(TableDetection.FromDepthHits(pts, nrm, Head, out _));
    }

    [Test]
    public void FanDirections_PointForwardAndDown()
    {
        var head = new Pose(Head.position, Quaternion.Euler(-40, 90, 0));   // looking up and to the right
        foreach (var d in TableDetection.FanDirections(head))
        {
            Assert.Less(d.y, -0.3f);
            Assert.Greater(d.x, 0.2f);
        }
    }
}

public class AutoCalibrationAndGrabSceneTests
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
        ctrl.target = GameObject.CreatePrimitive(PrimitiveType.Cylinder).transform; ctrl.target.SetParent(root.transform);
        ctrl.head = new GameObject("head").transform; ctrl.head.SetParent(root.transform); ctrl.head.position = new Vector3(0, 1.2f, 0);
        hands = new SimulatedHandSource(); ctrl.Hands = hands;
        ctrl.Init();
    }

    [TearDown] public void TearDown() { Object.DestroyImmediate(root); Physics.gravity = gravity; }

    [Test]
    public void AutoMode_WithoutDetector_FailsToNone_WithReason()
    {
        ctrl.StartCalibration("auto");
        Assert.AreEqual("none", ctrl.Calibrator.Stage);
        Assert.AreEqual("no_detector", ctrl.Calibrator.Error);
    }

    [Test]
    public void AutoMode_DetectedTable_GoesToReviewWithSize()
    {
        ctrl.Calibrator.Begin("auto", new Pose(ctrl.head.position, Quaternion.identity));
        ctrl.OnDetected(new TableDetection.Result { pose = new Pose(new Vector3(0, 0.74f, 0.6f), Quaternion.identity), size = new Vector2(1.2f, 0.7f), quality = 1, source = "scene" }, null);
        Assert.AreEqual("review", ctrl.Calibrator.Stage);
        Assert.IsTrue(ctrl.ConfirmCalibration(out _));
        var s = new Formosa.MR.RemoteControl.StateMessage(); ctrl.FillState(s);
        Assert.AreEqual("done", s.calibration);
        Assert.AreEqual("scene", s.calibrationSource);
        Assert.AreEqual(1.2f, s.tableWidth, 1e-3);
        Assert.AreEqual(0.7f, s.tableDepth, 1e-3);
        Assert.AreEqual(0.74f, s.tableY, 1e-4);
    }

    [Test]
    public void SpawnedObject_CanBePinchedUp_AndShowsInState()
    {
        ctrl.StartCalibration("manual"); ctrl.ConfirmCalibration(out _);
        int id = ctrl.SpawnObject("cube", 0, 0);
        Physics.SyncTransforms();
        var cube = ctrl.objectsRoot.GetChild(0);
        hands.Set(Side.Left, new HandSample { palm = cube.position + Vector3.up * 0.08f, pinchPoint = cube.position + Vector3.up * 0.02f, rotation = Quaternion.identity, pinch = 0.95f });
        int events = 0; ctrl.GrabChanged += (g, oid, grabbed) => { if (grabbed && oid == id) events++; };
        ctrl.StepGrab(0.02f);
        var s = new Formosa.MR.RemoteControl.StateMessage(); ctrl.FillState(s);
        Assert.AreEqual(id, s.heldLeft);
        Assert.AreEqual(1, s.grabsLeft);
        Assert.AreEqual(1, events);
        Assert.IsTrue(ctrl.RemoveObject(id));
        Assert.IsNull(ctrl.Grabbers[0].Held, "removing a held object releases it");
    }
}
