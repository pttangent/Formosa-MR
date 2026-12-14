using Formosa.MR.Labs;
using NUnit.Framework;
using UnityEngine;

public class SurfaceAudioTests
{
    [Test]
    public void SampleBankHasNoClippingAndSilentLoopSeams()
    {
        foreach(SurfaceAudio.Sound sound in System.Enum.GetValues(typeof(SurfaceAudio.Sound)))
        {
            var data=SurfaceAudio.Synthesize(sound);
            float energy=0,peak=0;
            foreach(var v in data) { energy+=v*v; peak=Mathf.Max(peak,Mathf.Abs(v)); }
            Assert.Greater(energy/data.Length,.0001f,sound.ToString());
            Assert.Less(peak,1);
            Assert.Zero(data[0]);
            Assert.Zero(data[data.Length-1]);
        }
    }

    [Test]
    public void FabricStaysBelowForegroundSoundsAndIgnoresJitter()
    {
        Assert.Zero(SurfaceAudio.MotionGain(SurfaceAudio.Sound.Fabric,.04f));
        float peak=SurfaceAudio.MotionGain(SurfaceAudio.Sound.Fabric,2);
        Assert.AreEqual(-10f,20f*Mathf.Log10(peak/.115f),.001f);
        Assert.That(SurfaceAudio.MotionGain(SurfaceAudio.Sound.Fabric,.3f),Is.InRange(.49f*peak,.52f*peak));
        Assert.Less(SurfaceAudio.MotionGain(SurfaceAudio.Sound.Slide,2),.09f);
    }

    [Test]
    public void GloveProbesRespectRoundEdgesInsteadOfBoundingBoxCorners()
    {
        var p=new Vector3(1,1,1);
        var half=Vector3.one;
        Assert.AreEqual(p,SoundingPart.Nearest(PrimitiveType.Cube,p,half));
        Assert.AreEqual(1,SoundingPart.Nearest(PrimitiveType.Sphere,p,half).magnitude,.001f);
        var cylinder=SoundingPart.Nearest(PrimitiveType.Cylinder,p,half);
        Assert.AreEqual(1,cylinder.y);
        Assert.AreEqual(1,cylinder.x*cylinder.x+cylinder.z*cylinder.z,.001f);
    }
}
