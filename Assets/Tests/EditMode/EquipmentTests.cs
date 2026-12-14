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
    void Start(string mode)
    {
        lab.Begin(new LabContext{table=table,hands=hands,mode=mode},2);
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
    void Hold(int i,Vector3 p,float roll=0)=>hands.Set((Side)i,new HandSample{
        palm=p,grip=1,rotation=table.rotation*Quaternion.AngleAxis(roll,Vector3.forward)});
    void Step(int n=1)
    {
        for(int i=0;i<n;i++)
        {
            lab.PhysicsStep(.0125f);
            Physics.Simulate(.0125f);
            lab.Tick(.0125f);
        }
    }

    [TestCase("wheel")]
    [TestCase("bike")]
    [TestCase("turn")]
    [TestCase("box")]
    [TestCase("tower")]
    [TestCase("ladder")]
    [TestCase("stand")]
    public void Sandbox(string mode)
    {
        var saved=Physics.simulationMode;
        try
        {
            Physics.simulationMode=SimulationMode.Script;
            Start(mode);
            Physics.SyncTransforms();
            hands.Lose(Side.Left); hands.Lose(Side.Right);
            Step(10);
            var bodies=table.GetComponentsInChildren<Rigidbody>();
            var body=bodies[0];
            var p=body.position;
            var start=body.rotation;
            if(mode=="tower")
            {
                Assert.AreEqual(3,bodies.Length);
                // The right ring is immediately accessible, including with the opposite hand.
                var ring=bodies[1];
                var origin=ring.position;
                Assert.AreEqual(.057f,table.InverseTransformPoint(origin).y,.005f);
                void Move(float x,float y)=>Hold(0,origin+table.TransformDirection(x,y,-.0375f));
                Move(0,0);Step();
                for(int j=1;j<=8;j++){Move(.005f*j,0);Step();}
                Assert.Less(Vector3.Distance(origin,ring.position),.029f,"peg blocks lateral removal");
                for(int j=0;j<=42;j++){Move(0,.005f*j);Step();}
                for(int j=1;j<=26;j++){Move(-.004f*j,.21f);Step();}
                hands.Lose(Side.Left);Step(85);
                var end=table.InverseTransformPoint(ring.position);
                Assert.Less(Mathf.Abs(end.x),.06f);
                Assert.Less(end.y,.075f);
                Assert.IsFalse(lab.IsHolding);
            }
            else if(mode=="ladder")
            {
                var at=lab.Handle(1);
                Hold(1,at);Step();
                for(int j=1;j<=8;j++){Hold(1,at+Vector3.up*(j*.003f));Step();}
                for(int j=1;j<=30;j++){Hold(1,at+Vector3.up*.024f-table.forward*(j*.005f));Step();}
                Assert.Less(table.InverseTransformPoint(body.position).z,-.15f);
                hands.Lose(Side.Right);Step(32);
                Assert.Less(body.position.y,p.y-.04f);
            }
            else if(mode=="stand")
            {
                Assert.AreEqual(3,bodies.Length);
                foreach(var b in bodies)
                {
                    var before=b.position;
                    b.AddForce(-Vector3.up,ForceMode.Impulse);Step(2);
                    Assert.Less(b.position.y,before.y-.002f);
                    Step(40);
                    Assert.AreEqual(before.y,b.position.y,.0015f);
                }
            }
            else
            {
                var at=lab.Handle(0);
                Hold(0,at);Step();
                Assert.IsTrue(lab.IsHolding);
                if(mode=="box")
                {
                    var other=bodies[1].position;
                    for(int j=1;j<=36;j++){Hold(0,at+body.rotation*Vector3.forward*(j*.005f));Step();}
                    Assert.Greater((body.position-p).magnitude,.16f);
                    Assert.Less((bodies[1].position-other).magnitude,.005f);
                    Assert.Less((body.position-p).magnitude,.19f);
                }
                else if(mode=="turn")
                {
                    for(int j=1;j<=20;j++){Hold(0,at,2*j);Step();}
                    Assert.AreEqual(40,Quaternion.Angle(start,body.rotation),4);
                    Assert.Less(Quaternion.Angle(bodies[1].rotation,table.rotation),1);
                }
                else
                {
                    var axis=mode=="bike"?table.right:table.up;
                    for(int j=1;j<=180;j++)
                    {
                        var target=p+Quaternion.AngleAxis(j*5,axis)*(at-p);
                        Hold(0,target);Step();
                        Assert.Less(Vector3.Distance(target,lab.Handle(0)),.021f,"tracking step "+j);
                    }
                    Assert.GreaterOrEqual(lab.Successes,2);
                }
            }
            Assert.AreEqual("running",lab.State);
            lab.Pause();
            Assert.IsFalse(lab.IsHolding);
        }
        finally { Physics.simulationMode=saved; }
    }
}
