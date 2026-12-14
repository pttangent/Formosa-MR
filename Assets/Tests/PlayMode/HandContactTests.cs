using System.Collections;
using Formosa.MR.HandPhysics;
using Formosa.MR.HandTracking;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public class HandContactTests
{
    static HandSample Pose(Vector3 palm)
    {
        FingerChain Finger(float x,float length)
        {
            var a=palm+new Vector3(x,0,.035f);
            var z=Vector3.forward*length;
            return new FingerChain(a,a+.45f*z,a+.75f*z,a+z);
        }
        return new HandSample {
            palm=palm,wrist=palm-Vector3.forward*.047f,grip=.47f,
            thumb=Finger(.05f,.04f),index=Finger(.03f,.065f),middle=Finger(.01f,.075f),
            ring=Finger(-.01f,.068f),little=Finger(-.03f,.05f)
        };
    }

    [UnityTest]
    public IEnumerator BothHandsPushWithFingersEdgesAndWrist()
    {
        foreach (var side in new[]{Side.Left,Side.Right})
        foreach (var direction in new[]{Vector3.forward,Vector3.left,Vector3.right,Vector3.back})
        {
            var root=new GameObject("Contact test");
            try
            {
                var rig=new HandContactRig(root.transform,side);
                var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);
                floor.transform.SetParent(root.transform);
                floor.transform.position=Vector3.down*.5f;
                var cube=GameObject.CreatePrimitive(PrimitiveType.Cube);
                cube.transform.SetParent(root.transform);
                cube.transform.localScale=Vector3.one*.05f;
                cube.transform.position=Vector3.up*.025f;
                var body=cube.AddComponent<Rigidbody>();
                body.collisionDetectionMode=CollisionDetectionMode.ContinuousDynamic;
                var wait=new WaitForFixedUpdate();
                for(int step=0;step<=20;step++)
                {
                    rig.Move(Pose(direction*(-.20f+step*.01f)+Vector3.up*.025f),Time.fixedDeltaTime);
                    yield return wait;
                }
                Assert.Greater(Vector3.Dot(body.position,direction),.045f,side+" "+direction);
                var contacts=root.GetComponentsInChildren<CapsuleCollider>();
                Assert.AreEqual(20,contacts.Length);
                foreach(var c in contacts) Assert.IsTrue(c.enabled);
                rig.Disable();
                foreach(var c in contacts) Assert.IsFalse(c.enabled);
            }
            finally { Object.Destroy(root); }
            yield return null;
        }
    }
}
