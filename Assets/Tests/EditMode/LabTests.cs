using Formosa.MR.HandTracking;
using Formosa.MR.InputSimulation;
using Formosa.MR.Labs;
using Formosa.MR.Rehabilitation;
using NUnit.Framework;
using UnityEngine;

/// <summary>The four planned levels, driven by synthetic hands on a table at y = 0.75.</summary>
public class LabTests
{
    GameObject tableGo;
    Transform table;
    SimulatedHandSource hands;

    [SetUp] public void SetUp() { tableGo = new GameObject("table"); table = tableGo.transform; table.position = new Vector3(0, 0.75f, 0.45f); hands = new SimulatedHandSource(); }
    [TearDown] public void TearDown() { Object.DestroyImmediate(tableGo); }

    LabContext Ctx(string mode = "") => new LabContext { table = table, hands = hands, mode = mode, seed = 7 };

    /// <summary>Right hand with explicit fingertip / pinch point (table-local), palm above the fingertip.</summary>
    void Hand(Vector3 tipLocal, float pinch = 0, float grip = 0, Vector3? pinchLocal = null, Quaternion? rot = null)
    {
        var tip = table.TransformPoint(tipLocal);
        hands.Set(Side.Right, new HandSample
        {
            palm = tip + new Vector3(0, 0.03f, -0.06f), rotation = rot ?? Quaternion.identity, indexTip = tip,
            pinchPoint = table.TransformPoint(pinchLocal ?? tipLocal), pinch = pinch, grip = grip,
        });
    }

    [Test]
    public void Tabletop_TapNeedsRealContact_SlideFollowsTheFingertipIntoTheRing()
    {
        var lab = new TabletopLab();
        lab.Begin(Ctx(), 2);
        Assert.IsFalse(lab.SlideTrial);
        Hand(lab.DiscLocal + new Vector3(0, 0.06f, 0)); lab.Tick(0.02f);
        Assert.AreEqual(0, lab.Successes, "hovering 6 cm above is not a touch");
        Hand(lab.DiscLocal + new Vector3(0.01f, 0.012f, 0)); lab.Tick(0.02f);
        Assert.AreEqual(1, lab.Successes);
        Assert.IsTrue(lab.SlideTrial, "trials alternate");
        // drag along the table toward the goal in small steps
        var from = lab.PuckLocal; var to = lab.GoalLocal;
        for (int i = 0; i <= 60 && lab.State == "running"; i++) { Hand(Vector3.Lerp(from, to, i / 60f) + new Vector3(0, 0.012f, 0)); lab.Tick(0.03f); }
        Assert.AreEqual(2, lab.Successes);
        Assert.AreEqual("idle", lab.State, "set of 2 complete");
    }

    [Test]
    public void Tabletop_LiftedFingerDoesNotDragThePuck()
    {
        var lab = new TabletopLab();
        lab.Begin(Ctx("slide"), 5);
        var start = lab.PuckLocal;
        Hand(start + new Vector3(0, 0.08f, 0)); lab.Tick(0.03f);
        Hand(start + new Vector3(0.1f, 0.08f, 0)); lab.Tick(0.03f);
        Assert.Less(Vector3.Distance(start, lab.PuckLocal), 0.001f);
    }

    [Test]
    public void Mechanical_ButtonKnobLever_InTurn()
    {
        var lab = new MechanicalLab();
        lab.Begin(Ctx(), 3);
        Assert.AreEqual("button", lab.Device);
        var b = lab.ButtonAt;
        Hand(b + Vector3.up * 0.08f); lab.Tick(0.02f);
        Hand(b + Vector3.up * (MechanicalLab.CapTop - 0.005f)); lab.Tick(0.02f);
        Assert.AreEqual(0, lab.Successes, "half-way is not a press");
        Hand(b + Vector3.up * (MechanicalLab.CapTop - 0.02f)); lab.Tick(0.02f);
        Assert.AreEqual(1, lab.Successes);
        Assert.AreEqual("knob", lab.Device);

        // pinch the knob and roll the wrist until the pointer meets the mark
        var top = lab.KnobAt + Vector3.up * MechanicalLab.KnobTop;
        float need = Mathf.DeltaAngle(lab.KnobAngle, lab.KnobTarget);
        for (int i = 0; i <= 40; i++)
        {
            var rot = Quaternion.Euler(0, need * Mathf.Min(1f, i / 30f), 0);
            Hand(top, 1f, 0, top, rot); lab.Tick(0.05f);
        }
        Assert.AreEqual(2, lab.Successes, "held on the mark for 0.5 s");
        Assert.AreEqual("lever", lab.Device);

        var h = lab.LeverHandleLocal;
        Hand(h, 0, 1f, h); lab.Tick(0.02f);
        for (int i = 0; i <= 20; i++) { var p = h + new Vector3(0, 0, -0.25f * i / 20f); hands.Set(Side.Right, new HandSample { palm = table.TransformPoint(p), indexTip = table.TransformPoint(p), pinchPoint = table.TransformPoint(p), grip = 1f, rotation = Quaternion.identity }); lab.Tick(0.02f); }
        Assert.AreEqual(3, lab.Successes);
        Assert.AreEqual("idle", lab.State);
    }

    [Test]
    public void Assembly_PegsGoIntoMatchingHoles_WrongHoleBouncesBack()
    {
        var lab = new AssemblyLab();
        lab.Begin(Ctx(), 3);
        int peg = 0, wrong = -1, right = -1;
        for (int i = 0; i < AssemblyLab.Count; i++) { if (lab.HoleColor(i) == lab.PegColor(peg)) right = i; else if (wrong < 0) wrong = i; }
        void Carry(int p, Vector3 to)
        {
            var at = lab.PegLocal(p);
            Hand(at, 1f, 0, at); lab.Tick(0.02f);
            Assert.AreEqual(p, lab.Held(1));
            var above = to + Vector3.up * 0.06f;
            Hand(above, 1f, 0, above); lab.Tick(0.02f);
            Hand(above, 0f, 0, above); lab.Tick(0.02f);   // let go
        }
        Carry(peg, lab.HoleLocal(wrong));
        Assert.IsFalse(lab.PegPlaced(peg)); Assert.AreEqual(1, lab.Misses);
        Carry(peg, lab.HoleLocal(right));
        Assert.IsTrue(lab.PegPlaced(peg)); Assert.AreEqual(1, lab.Successes);
        // dropping on the open table stands the peg up there
        Carry(1, new Vector3(-0.2f, 0, -0.1f));
        Assert.AreEqual(AssemblyLab.PegH * 0.5f, lab.PegLocal(1).y, 1e-4f);
        Assert.AreEqual(-0.2f, lab.PegLocal(1).x, 0.02f);
    }

    [Test]
    public void Physics_BlockRestingInTheZoneScores_AndANewOneAppears()
    {
        var lab = new HandPhysicsLab();
        lab.Begin(Ctx(), 5);
        Assert.AreEqual(2, lab.Blocks.Count);
        var rb = lab.Blocks[0];
        rb.isKinematic = false;
        rb.position = table.TransformPoint(lab.ZoneLocal + Vector3.up * 0.025f); rb.transform.position = rb.position;
        rb.linearVelocity = Vector3.zero;
        for (int i = 0; i < 30; i++) lab.Tick(0.02f);
        Assert.AreEqual(1, lab.Successes);
        Assert.AreEqual(2, lab.Blocks.Count, "replacement spawned");
    }

    [Test]
    public void PoorPosture_DoesNotCount_InStrictMode()
    {
        var lab = new TabletopLab();
        var c = Ctx("tap"); c.postureOk = () => false;
        lab.Begin(c, 3);
        Hand(lab.DiscLocal + new Vector3(0, 0.01f, 0)); lab.Tick(0.02f);
        Assert.AreEqual(0, lab.Successes); Assert.AreEqual(1, lab.Misses);
    }

    [Test]
    public void SurfaceRefiner_LiftsATableThatSitsBelowTheRealOne()
    {
        var r = new SurfaceRefiner();
        // real table top is 2 cm above the virtual one: a resting fingertip reads +2 cm + tip radius
        var tip = table.TransformPoint(new Vector3(0.05f, 0.02f + SurfaceRefiner.TipRadius, 0));
        hands.Set(Side.Right, new HandSample { indexTip = tip, palm = tip + new Vector3(0, 0.02f, -0.05f), pinchPoint = tip, rotation = Quaternion.identity });
        float shift = 0;
        for (int i = 0; i < 60 && shift == 0; i++) shift = r.Step(hands, table, new Vector2(0.9f, 0.6f), 0.02f);
        Assert.AreEqual(0.02f, shift, 0.002f);
        // a hand hovering high above is ignored
        var r2 = new SurfaceRefiner();
        var high = table.TransformPoint(new Vector3(0, 0.12f, 0));
        hands.Set(Side.Right, new HandSample { indexTip = high, palm = high + Vector3.up * 0.02f, pinchPoint = high, rotation = Quaternion.identity });
        for (int i = 0; i < 100; i++) Assert.AreEqual(0, r2.Step(hands, table, new Vector2(0.9f, 0.6f), 0.02f));
    }
}
