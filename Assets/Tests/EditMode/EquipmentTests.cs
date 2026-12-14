using Formosa.MR.HandTracking;
using Formosa.MR.InputSimulation;
using Formosa.MR.Labs;
using NUnit.Framework;
using UnityEngine;

public class EquipmentTests
{
    Transform table;
    SimulatedHandSource hands;
    EquipmentLab lab;

    [SetUp] public void Setup()
    {
        table=new GameObject("Table").transform;
        table.SetPositionAndRotation(new Vector3(1,.76f,-1),Quaternion.Euler(0,37,0));
        hands=new SimulatedHandSource();
        lab=(EquipmentLab)LabCatalog.Create("equipment");
    }
    [TearDown] public void Cleanup()=>Object.DestroyImmediate(table.gameObject);
    void Open(Side side,float size=1)
    {
        var p=table.TransformPoint(side==Side.Left?-.12f:.12f,.14f,0);
        FingerChain Bone(float x)=>new FingerChain(p+size*new Vector3(x,.09f,0),p,p,p+size*new Vector3(x,.18f,0));
        hands.Set(side,new HandSample{wrist=p,index=Bone(-.03f),middle=Bone(0),little=Bone(.03f)});
    }
    void Tick(int n=1){for(int i=0;i<n;i++) lab.Tick(.025f);}
    void Start(string mode,EquipmentSettings tuning=null)
    {
        lab.Begin(new LabContext{table=table,hands=hands,mode=mode,equipment=tuning??new EquipmentSettings()},2);
        Open(Side.Left); Open(Side.Right); Tick(42);
        Assert.AreEqual(mode,lab.Step);
        Assert.AreEqual(0,lab.Successes);
    }
    [Test] public void FitNeedsTwoStableHandsAndFreezesBothDiameters()
    {
        lab.Begin(new LabContext{table=table,hands=hands,mode="box"});
        Open(Side.Right,1.1f); Tick(60);
        Open(Side.Left,.85f); Tick(25); hands.Lose(Side.Right); Tick();
        Assert.AreEqual(0,lab.FitProgress);
        Open(Side.Right,1.1f); Tick(22);
        Assert.AreEqual(0,table.GetChild(0).childCount);
        Tick(22);
        Open(Side.Left,1.15f); Tick(90);
        Assert.AreEqual(.85f,lab.HandScale.x,.001f);
        Assert.AreEqual(1.1f,lab.HandScale.y,.001f);
        Assert.AreEqual(.975f,table.GetChild(0).localScale.x,.001f);
        lab.End();
        Assert.AreEqual(0,table.childCount);
    }
    // A closed hand round a 34 mm handle: palm on one face, four fingers curled past the far side.
    static HandSample Wrap(Vector3 c,Vector3 axis,Vector3 approach,Quaternion rotation,float grip=1,bool curl=true)
    {
        axis=axis.normalized; var u=approach.normalized; var w=Vector3.Cross(axis,u).normalized;
        Vector3 At(float x,float deg){float a=deg*Mathf.Deg2Rad;return c+axis*x+.024f*(-u*Mathf.Cos(a)+w*Mathf.Sin(a));}
        FingerChain Finger(float x)=>curl?new FingerChain(At(x,80),At(x,130),At(x,180),At(x,230)):
            new FingerChain(c-u*.024f+axis*x+w*.02f,c-u*.024f+axis*x+w*.05f,c-u*.024f+axis*x+w*.07f,c-u*.024f+axis*x+w*.09f);
        var palm=c-u*.024f;
        return new HandSample{palm=palm,wrist=palm-w*.05f,grip=grip,rotation=rotation,
            index=Finger(.03f),middle=Finger(.01f),ring=Finger(-.01f),little=Finger(-.03f)};
    }
    // Thumb and index pads on the top and bottom of a horizontal ring rim.
    static HandSample Pinch(Vector3 rim,float tube)
    {
        FingerChain Pad(float s){var t=rim+Vector3.up*(s*(tube+.003f));return new FingerChain(t-Vector3.forward*.05f,t-Vector3.forward*.03f,t-Vector3.forward*.012f,t);}
        return new HandSample{palm=rim-Vector3.forward*.06f,pinchPoint=rim,pinch=1,rotation=Quaternion.identity,thumb=Pad(1),index=Pad(-1)};
    }
    void Step(int n=1)
    {
        for(int i=0;i<n;i++)
        {
            lab.PhysicsStep(.0125f);
            Physics.Simulate(.0125f);
            lab.Tick(.0125f);
        }
    }
    ArticulationBody[] Links()=>System.Array.FindAll(table.GetComponentsInChildren<ArticulationBody>(),a=>!a.isRoot);
    static EquipmentSettings Free=>new EquipmentSettings{resistance=0,hold=0};

    T Run<T>(System.Func<T> body)
    {
        var saved=Physics.simulationMode;
        try{Physics.simulationMode=SimulationMode.Script;return body();}
        finally{Physics.simulationMode=saved;}
    }

    [TestCase("wheel")]
    [TestCase("bike")]
    public void CrankFollowsAClosedHandAndStaysOnItsAxle(string mode)=>Run(()=>
    {
        Start(mode,Free);
        Physics.SyncTransforms();
        Step(4);
        var link=Links()[0];
        var hub=link.transform.position;
        var axis=mode=="bike"?table.right:table.up;
        var at=lab.Handle(0);
        float radius=Vector3.ProjectOnPlane(at-hub,axis).magnitude;
        var approach=mode=="bike"?-table.up:-table.forward;
        hands.Set(Side.Left,Wrap(at,mode=="bike"?table.right:table.up,approach,table.rotation));
        Step();
        Assert.IsTrue(lab.IsHolding);
        for(int j=1;j<=150;j++)
        {
            // The hand turns with the crank, as a real closed hand does.
            var turn=Quaternion.AngleAxis(j*3,axis);
            var target=hub+turn*(at-hub);
            hands.Set(Side.Left,Wrap(target,mode=="bike"?table.right:table.up,turn*approach,turn*table.rotation));
            Step();
            Assert.Less(Vector3.Distance(target,lab.Handle(0)),.03f,"tracking step "+j);
            Assert.AreEqual(radius,Vector3.ProjectOnPlane(lab.Handle(0)-hub,axis).magnitude,.002f,"handle left its circle");
            Assert.Less((link.transform.position-hub).magnitude,.002f,"axle moved");
        }
        Assert.GreaterOrEqual(lab.Successes,1);
        return 0;
    });

    [Test]
    public void PullingAHandleAwayLetsGoInsteadOfTearingItOff()=>Run(()=>
    {
        Start("bike",new EquipmentSettings{resistance=.8f});
        Physics.SyncTransforms(); Step(4);
        var link=Links()[0];
        var hub=link.transform.position;
        var at=lab.Handle(0);
        hands.Set(Side.Left,Wrap(at,table.right,-table.up,table.rotation)); Step();
        Assert.IsTrue(lab.IsHolding);
        for(int j=1;j<=30;j++){hands.Set(Side.Left,Wrap(at-table.forward*(j*.01f)+Vector3.up*(j*.006f),table.right,-table.up,table.rotation));Step();}
        Assert.IsFalse(lab.IsHolding,"grip must slip");
        Assert.GreaterOrEqual(lab.Slips,1);
        Assert.Less((link.transform.position-hub).magnitude,.002f);
        Assert.AreEqual((at-hub).magnitude,(lab.Handle(0)-hub).magnitude,.003f);
        return 0;
    });

    [Test]
    public void FastHandAgainstHighResistanceSlips()=>Run(()=>
    {
        Start("wheel",new EquipmentSettings{resistance=1,slip=.03f});
        Physics.SyncTransforms(); Step(4);
        var hub=Links()[0].transform.position;
        var at=lab.Handle(0);
        hands.Set(Side.Left,Wrap(at,table.up,-table.forward,table.rotation)); Step();
        Assert.IsTrue(lab.IsHolding);
        for(int j=1;j<=40 && lab.IsHolding;j++)
        {
            hands.Set(Side.Left,Wrap(hub+Quaternion.AngleAxis(j*12,table.up)*(at-hub),table.up,-table.forward,table.rotation));
            Step();
        }
        Assert.IsFalse(lab.IsHolding);
        Assert.GreaterOrEqual(lab.Slips,1);
        return 0;
    });

    [Test]
    public void OpenHandOrBarePalmCannotTakeAHandle()=>Run(()=>
    {
        Start("box",Free);
        Physics.SyncTransforms(); Step(2);
        var at=lab.Handle(0);
        hands.Set(Side.Left,new HandSample{palm=at,grip=1,rotation=table.rotation}); Step(3);
        Assert.IsFalse(lab.IsHolding,"palm alone");
        hands.Set(Side.Left,Wrap(at,table.right,-table.up,table.rotation,1,false)); Step(3);
        Assert.IsFalse(lab.IsHolding,"flat fingers");
        hands.Set(Side.Left,Wrap(at,table.right,-table.up,table.rotation,.2f)); Step(3);
        Assert.IsFalse(lab.IsHolding,"weak grip");
        hands.Set(Side.Left,Wrap(at,table.right,-table.up,table.rotation)); Step();
        Assert.IsTrue(lab.IsHolding);
        return 0;
    });

    [Test]
    public void SliderCountsFullStrokesAndStaysOnItsRail()=>Run(()=>
    {
        var tuning=new EquipmentSettings{resistance=0,hold=0,boxStroke=.18f};
        Start("box",tuning);
        Physics.SyncTransforms(); Step(2);
        var link=Links()[0];
        var p=link.transform.position;
        var rail=link.transform.forward;
        var other=Links()[1].transform.position;
        var at=lab.Handle(0);
        void To(float z){hands.Set(Side.Left,Wrap(at+rail*z,table.right,-table.up,table.rotation));Step();}
        To(0);
        Assert.IsTrue(lab.IsHolding);
        for(int j=1;j<=24;j++) To(.005f*j);
        for(int j=1;j<=48;j++) To(.12f-.005f*j);
        for(int j=1;j<=48;j++) To(-.12f+.005f*j);
        for(int j=1;j<=48;j++) To(.12f-.005f*j);
        Assert.IsTrue(lab.IsHolding);
        Assert.Less(Vector3.ProjectOnPlane(link.transform.position-p,rail).magnitude,.002f,"left the rail");
        Assert.LessOrEqual(Mathf.Abs(Vector3.Dot(link.transform.position-p,rail)),.0905f);
        Assert.Less((Links()[1].transform.position-other).magnitude,.002f);
        Assert.GreaterOrEqual(lab.Successes,3);
        return 0;
    });

    [Test]
    public void RotatorFollowsWristRollWithinItsLimits()=>Run(()=>
    {
        Start("turn",new EquipmentSettings{resistance=0,hold=0,turnArc=60});
        Physics.SyncTransforms(); Step(2);
        var link=Links()[0];
        var start=link.transform.rotation;
        var at=lab.Handle(0);
        void Roll(float deg){hands.Set(Side.Left,Wrap(at,table.up,table.forward,table.rotation*Quaternion.AngleAxis(deg,Vector3.forward)));Step();}
        Roll(0);
        Assert.IsTrue(lab.IsHolding);
        for(int j=1;j<=20;j++) Roll(2*j);
        Assert.AreEqual(40,Quaternion.Angle(start,link.transform.rotation),5);
        for(int j=19;j>=-20;j--) Roll(2*j);
        for(int j=-19;j<=20;j++) Roll(2*j);
        Assert.GreaterOrEqual(lab.Successes,2);
        Assert.Less(Quaternion.Angle(Links()[1].transform.rotation,table.rotation),1);
        return 0;
    });

    [Test]
    public void LadderBarIsLiftedOnlyByAClosedHandAndNeverSnaps()=>Run(()=>
    {
        Start("ladder",Free);
        Physics.SyncTransforms(); Step(10);
        var bar=table.GetComponentsInChildren<Rigidbody>()[0];
        var p=bar.position;
        var at=lab.Handle(1);
        void To(Vector3 q){hands.Set(Side.Right,Wrap(q,table.right,-table.forward,table.rotation));Step();}
        To(at);
        Assert.IsTrue(lab.IsHolding);
        for(int j=1;j<=8;j++) To(at+Vector3.up*(j*.003f));
        for(int j=1;j<=30;j++) To(at+Vector3.up*.024f-table.forward*(j*.005f));
        Assert.Less(table.InverseTransformPoint(bar.position).z,-.15f);
        Assert.Less(Vector3.Distance(lab.Handle(1),at+Vector3.up*.024f-table.forward*.15f),.03f,"bar stays in the hand");
        // Released clear of the rack: it falls; nothing pulls it back onto a rung.
        hands.Lose(Side.Right);Step(32);
        Assert.Less(bar.position.y,p.y-.04f);
        Assert.Less(table.InverseTransformPoint(bar.position).z,-.15f);
        return 0;
    });

    [Test]
    public void RingIsPinchedOffItsSpindle()=>Run(()=>
    {
        Start("tower",Free);
        Physics.SyncTransforms(); Step(10);
        var bodies=System.Array.FindAll(table.GetComponentsInChildren<Rigidbody>(),b=>!b.name.StartsWith("Physics hand"));
        Assert.AreEqual(3,bodies.Length);
        var ring=bodies[1];
        var origin=ring.position;
        float d=.1f;
        var rim=origin-table.forward*(.375f*d);
        hands.Set(Side.Left,Pinch(rim,.125f*d));Step();
        Assert.IsTrue(lab.IsHolding);
        for(int j=1;j<=42;j++){hands.Set(Side.Left,Pinch(rim+Vector3.up*(.005f*j),.125f*d));Step();}
        Assert.Greater(ring.position.y,origin.y+.15f);
        hands.Lose(Side.Left);Step(85);
        Assert.IsFalse(lab.IsHolding);
        return 0;
    });

    [Test]
    public void StandButtonsReturnAndCountOnlyFullPresses()=>Run(()=>
    {
        Start("stand",new EquipmentSettings{hold=0,pressDepth=.006f});
        Physics.SyncTransforms(); Step(4);
        var links=Links();
        Assert.AreEqual(3,links.Length);
        foreach(var b in links)
        {
            var before=b.transform.position;
            for(int k=0;k<6;k++){b.AddForce(-table.up*40);Step();}
            Assert.Less(Vector3.Dot(b.transform.position-before,table.up),-.004f);
            Step(60);
            Assert.AreEqual(0,Vector3.Dot(b.transform.position-before,table.up),.0015f);
        }
        Assert.AreEqual(3,lab.Successes);
        return 0;
    });

    [Test]
    public void DifficultyChangesTheEquipment()
    {
        var easy=EquipmentSettings.Preset("easy"); var hard=EquipmentSettings.Preset("hard");
        Assert.Less(easy.resistance,hard.resistance);
        Assert.Greater(easy.ringHole,hard.ringHole);
        Assert.Greater(easy.rungSpacing,hard.rungSpacing);
        Assert.Greater(easy.SlipDistance,hard.SlipDistance);
        var wild=new EquipmentSettings{resistance=9,rungs=40,ringHole=1,slip=0}.Clamped();
        Assert.AreEqual(.05f,wild.slip,1e-5f);
        Assert.AreEqual(1,wild.resistance); Assert.AreEqual(8,wild.rungs); Assert.AreEqual(.07f,wild.ringHole,1e-5f);
        Run(()=>
        {
            Start("tower",hard);
            var right=table.GetComponentsInChildren<Rigidbody>()[1];
            Assert.AreEqual(.17f,Mathf.Abs(table.InverseTransformPoint(right.position).x),.01f);
            Assert.Greater(table.InverseTransformPoint(right.position).y,.14f);
            lab.End();
            Start("ladder",hard);
            Assert.AreEqual(.12f,lab.Reach,.001f);
            return 0;
        });
    }

    [Test]
    public void TwoHandsOnTheCrankHoldEachOtherAndStayOnTheirHandles()=>Run(()=>
    {
        Start("bike",new EquipmentSettings{resistance=.4f,slip=.2f});
        Physics.SyncTransforms(); Step(4);
        var link=Links()[0];
        var start=link.transform.rotation;
        var a=lab.Handle(0); var b=lab.Handle(1);
        hands.Set(Side.Left,Wrap(a,table.right,-table.up,table.rotation));
        hands.Set(Side.Right,Wrap(b,table.right,-table.up,table.rotation));
        Step();
        Assert.IsTrue(lab.Holds(0) && lab.Holds(1));
        // Cranks are 180 degrees apart: pushing both hands forward asks the shaft to turn both ways.
        for(int j=1;j<=30;j++)
        {
            hands.Set(Side.Left,Wrap(a+table.forward*(j*.002f),table.right,-table.up,table.rotation));
            hands.Set(Side.Right,Wrap(b+table.forward*(j*.002f),table.right,-table.up,table.rotation));
            Step();
            for(int i=0;i<2;i++)
            {
                Assert.IsTrue(lab.Holds(i),"hand "+i+" let go at step "+j);
                Assert.IsTrue(lab.HandShift(i,out _,out var to,out _));
                Assert.Less(Vector3.Distance(to,lab.GraspPoint(i)),1e-4f);
                // The physics hand is held on its handle by the joint, whatever the tracked hand does.
                Assert.Less(Vector3.ProjectOnPlane(lab.GraspPoint(i)-lab.Handle(i),table.right).magnitude,.03f,"hand "+i+" left the handle");
            }
        }
        Assert.Less(Quaternion.Angle(start,link.transform.rotation),12,"opposing hands hold the shaft");
        // One hand opens: it lets go at once; the other keeps its grip.
        var open=Wrap(a,table.right,-table.up,table.rotation,.2f);
        hands.Set(Side.Left,open); Step();
        Assert.IsFalse(lab.Holds(0));
        Assert.IsTrue(lab.Holds(1));
        return 0;
    });
}
