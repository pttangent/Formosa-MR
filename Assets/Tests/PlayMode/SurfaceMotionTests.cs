using System.Collections;
using System.Linq;
using Formosa.MR.Labs;
using Formosa.MR.HandTracking;
using Formosa.MR.InputSimulation;
using Formosa.MR.Rehabilitation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public class SurfaceMotionTests
{
    [UnityTest]
    public IEnumerator ClapWithBriefOcclusionTriggersOnce()
    {
        var go=new GameObject("Clap");
        try
        {
            var detector=go.AddComponent<ClapSequence>();
            yield return null;
            var hands=new SimulatedHandSource();
            int count=0;
            foreach(float span in new[]{.23f,.21f,.13f,0,.06f,.05f,.06f,.05f})
            {
                hands.Set(Side.Left,new HandSample{palm=Vector3.left*span*.5f,palmNormal=Vector3.right});
                hands.Set(Side.Right,new HandSample{palm=Vector3.right*span*.5f,palmNormal=Vector3.left});
                if(span==0) hands.Lose(Side.Right);
                if(detector.Sample(hands,.025f)) count++;
            }
            Assert.AreEqual(1,count);
        }
        finally { Object.Destroy(go); }
    }

    [UnityTest]
    public IEnumerator PhysicalDropSoundsButSlidingGloveIsSilent()
    {
        var root=new GameObject("Acoustics");
        try
        {
            var fx=root.AddComponent<Fx>();
            fx.fingertipShadows=false;
            var hands=new SimulatedHandSource();
            fx.Hands=hands;
            root.AddComponent<SurfaceAudio>();
            var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.SetParent(root.transform);
            floor.transform.position=Vector3.down*.5f;
            var block=GameObject.CreatePrimitive(PrimitiveType.Cube);
            block.transform.SetParent(root.transform);
            block.transform.localScale=Vector3.one*.1f;
            block.transform.position=Vector3.up*.18f;
            var rb=block.AddComponent<Rigidbody>();
            SoundingPart.Attach(block,PrimitiveType.Cube,SurfaceAudio.Sound.Wood);
            yield return new WaitForSeconds(.4f);
            bool Has(string name)=>root.GetComponentsInChildren<AudioSource>().Any(v=>v.clip && v.clip.name==name);
            Assert.IsTrue(Has("Wood"));
            rb.isKinematic=true;
            float start=Time.time;
            while (Time.time-start<.2f)
            {
                hands.Set(Side.Left,new HandSample {palm=Vector3.up,indexTip=block.transform.position+
                    new Vector3(-.03f+(Time.time-start)*.3f,.054f,0)});
                yield return null;
            }
            Assert.IsFalse(Has("Fabric"),"no glove rubbing sound");
            hands.Lose(Side.Left);
            yield return new WaitForSeconds(.25f);
            Assert.IsFalse(Has("Fabric"));
        }
        finally { Object.Destroy(root); }
    }
}
