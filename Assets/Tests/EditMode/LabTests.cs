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
        var pinchAt = table.TransformPoint(pinchLocal ?? tipLocal);
        var h = new HandSample
        {
            palm = tip + new Vector3(0, 0.03f, -0.06f), rotation = rot ?? Quaternion.identity, indexTip = tip,
            pinchPoint = pinchAt, pinch = pinch, grip = grip,
        };
        if (pinch > 0)
        {
            // Thumb and index pads on opposite faces of whatever sits at the pinch point.
            FingerChain Pad(float s) { var t = pinchAt + table.right * (s * .019f); return new FingerChain(t - table.forward * .05f, t - table.forward * .03f, t - table.forward * .012f, t); }
            h.thumb = Pad(-1); h.index = Pad(1);
        }
        hands.Set(Side.Right, h);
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

    [TestCase("above")]
    [TestCase("rim")]
    [TestCase("wrong")]
    [TestCase("guided")]
    public void Assembly_RealBoreNeedsPhysicalInsertion(string trial)
    {
        var saved=Physics.simulationMode;
        Physics.simulationMode=SimulationMode.Script;
        var lab=new AssemblyLab();
        try
        {
            var floor=tableGo.AddComponent<BoxCollider>();
            floor.center=new Vector3(0,-.01f,0);
            floor.size=new Vector3(.8f,.02f,.6f);
            lab.Begin(Ctx(),1);
            Physics.SyncTransforms();
            var start=lab.PegLocal(0);
            var hole=lab.HoleLocal(trial=="wrong"?1:0);
            var over=new Vector3(hole.x+(trial=="rim" ? .022f : 0),.126f,hole.z);
            void Step(Vector3 p,bool hold=true)
            {
                Hand(p,hold?1:0,0,p);
                lab.PhysicsStep(.01f);
                Physics.Simulate(.01f);
                lab.Tick(.01f);
            }
            void Move(Vector3 a,Vector3 b)
            {
                int n=Mathf.CeilToInt((b-a).magnitude/.004f);
                for(int j=1;j<=n;j++) Step(Vector3.Lerp(a,b,(float)j/n));
            }
            Step(start);
            Assert.IsTrue(lab.IsHolding);
            var high=new Vector3(start.x,over.y,start.z);
            Move(start,high);
            Move(high,over);
            for(int j=0;j<8;j++) Step(over);
            var down=new Vector3(over.x,.043f,over.z);
            if(trial=="above")
            {
                Step(over,false);
                Assert.Greater(lab.PegLocal(0).y,.115f);
            }
            else
            {
                Move(over,down);
                for(int j=0;j<10;j++) Step(down);
                Assert.AreEqual(0,lab.Successes);
                if(trial=="rim") Assert.Greater(lab.PegLocal(0).y,.062f);
            }
            for(int j=0;j<65;j++) Step(over,false);
            if(trial=="above")
            {
                // Closing fingers again on an already dropped peg isn't an insertion.
                var at=lab.PegLocal(0);
                Step(at);
                for(int j=0;j<35;j++) Step(at,false);
            }
            Assert.AreEqual(trial=="guided"?1:0,lab.Successes);
            Assert.AreEqual(trial=="wrong"?1:0,lab.Misses);
            if(trial=="guided" || trial=="wrong")
            {
                Assert.Less((lab.PegLocal(0)-down).magnitude,.005f);
                Step(down);
                Move(down,over);
                Assert.Greater(lab.PegLocal(0).y,.115f);
                Assert.IsFalse(lab.PegPlaced(0));
            }
        }
        finally {lab.End(); Physics.simulationMode=saved;}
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

    // Every level reports its pieces, and each can be dragged to a new table spot that the level then uses.
    [TestCase("physics")]
    [TestCase("mechanical")]
    [TestCase("assembly")]
    [TestCase("tabletop")]
    public void LevelPiecesAreListedAndMovable(string kind)
    {
        var lab = LabCatalog.Create(kind);
        lab.Begin(new LabContext { table = table, hands = hands, seed = 7, tableSize = new Vector2(.9f, .6f) }, 3);
        try
        {
            Assert.Greater(lab.Items.Count, 0);
            foreach (var item in lab.Items)
            {
                var at = item.get();
                if (float.IsNaN(at.x)) continue;
                Assert.IsTrue(lab.MoveItem(item.id, .1f, .05f), item.label);
                var now = item.get();
                Assert.AreEqual(.1f, now.x, .002f, item.label);
                Assert.AreEqual(.05f, now.z, .002f, item.label);
                Assert.AreEqual(at.y, now.y, .02f, item.label + " keeps its height");
                Assert.IsTrue(lab.MoveItem(item.id, 5, 5));
                Assert.LessOrEqual(item.get().x, .45f, "kept on the table");
            }
            Assert.IsFalse(lab.MoveItem(99, 0, 0));
        }
        finally { lab.End(); }
        Assert.IsFalse(lab.MoveItem(1, 0, 0), "nothing to move once the level ended");
    }

    [Test]
    public void MovedButtonStillCountsPresses()
    {
        var lab = new MechanicalLab();
        lab.Begin(new LabContext { table = table, hands = hands, mode = "button", seed = 7 }, 2);
        try
        {
            var button = System.Linq.Enumerable.First(lab.Items, i => i.kind == "button");
            lab.MoveItem(button.id, .2f, .12f);
            Assert.Less(Vector3.Distance(new Vector3(.2f, 0, .12f), lab.ButtonAt), .001f);
            for (int k = 0; k < 2; k++)
            {
                for (float y = .08f; y > .01f; y -= .004f) { Hand(lab.ButtonAt + Vector3.up * y); lab.Tick(.02f); }
                for (float y = .01f; y < .08f; y += .006f) { Hand(lab.ButtonAt + Vector3.up * y); lab.Tick(.02f); }
            }
            Assert.GreaterOrEqual(lab.Successes, 1);
        }
        finally { lab.End(); }
    }

    [Test]
    public void FreeButtonClicksOnceAtTheBottomAndRearms()
    {
        var go = new GameObject("button");
        go.transform.SetParent(table, false);
        var b = PushButton.Build(go, hands);
        void Tip(float y) { Hand(new Vector3(0, y, 0)); b.Step(.02f); }
        Tip(.06f);
        for (float y = .04f; y > .005f; y -= .002f) Tip(y);
        Assert.AreEqual(1, b.Presses);
        Tip(.016f); Tip(.016f);
        Assert.AreEqual(1, b.Presses, "no repeat while held");
        hands.Lose(Side.Right);
        for (int i = 0; i < 40; i++) b.Step(.02f);
        for (float y = .04f; y > .005f; y -= .002f) Tip(y);
        Assert.AreEqual(2, b.Presses);
    }
}
