using System.Collections;
using Formosa.MR.HandPhysics;
using Formosa.MR.HandTracking;
using Formosa.MR.InputSimulation;
using Formosa.MR.Labs;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public class EquipmentContactTests
{
    static HandSample Grip(Vector3 p)
    {
        FingerChain Finger(float x)
        {
            var at=p+Vector3.right*x;
            return new FingerChain(at+Vector3.forward*.025f,at+Vector3.forward*.033f+Vector3.down*.022f,
                at+Vector3.down*.036f,at-Vector3.forward*.015f-Vector3.up*.017f);
        }
        return new HandSample{palm=p,wrist=p-Vector3.forward*.045f,grip=.95f,rotation=Quaternion.identity,
            thumb=Finger(.038f),index=Finger(.03f),middle=Finger(.01f),ring=Finger(-.01f),little=Finger(-.03f)};
    }
    [UnityTest]
    public IEnumerator OneGloveDrivesBothPedalsThenReleases()
    {
        var table=new GameObject("Sandbox");
        table.transform.position=new Vector3(0,2,2);
        var lab=new EquipmentLab();
        try
        {
            var rig=new HandContactRig(table.transform,Side.Left);
            var hands=new SimulatedHandSource();
            var rigs=new[]{rig,null};
            lab.Begin(new LabContext{mode="bike",hands=hands,table=table.transform},1);
            lab.UseFit(Vector2.one);
            yield return null;
            var at=lab.Handle(0);
            var hub=table.transform.TransformPoint(0,.161f,0);
            for(int i=0;i<=80;i++)
            {
                var target=hub+Quaternion.AngleAxis(i*5,Vector3.right)*(at-hub);
                var sample=Grip(target);
                hands.Set(Side.Left,sample);
                rig.Move(sample,Time.fixedDeltaTime);
                lab.PhysicsStep(Time.fixedDeltaTime,rigs);
                yield return new WaitForFixedUpdate();
                Assert.IsTrue(lab.IsHolding);
                Assert.Less(Vector3.Distance(target,lab.Handle(0)),.026f,"crank "+i);
                Assert.Less((lab.Handle(0)+lab.Handle(1)-2*hub).magnitude,.004f);
            }
            Assert.AreEqual("running",lab.State);
            Assert.GreaterOrEqual(lab.Successes,1);
            hands.Lose(Side.Left);rig.Disable();
            lab.PhysicsStep(Time.fixedDeltaTime,rigs);
            Assert.IsFalse(lab.IsHolding);
        }
        finally {lab.End();Object.Destroy(table);}
    }
}
