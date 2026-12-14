using System.Collections.Generic;
using Formosa.MR.Rehabilitation;
using Formosa.MR.RemoteControl;
using NUnit.Framework;
using UnityEngine;

public class StartMenuTests
{
    [Test]
    public void Poke_CapsTravelEightMillimetresToTheSdkPlaneAtEitherScale()
    {
        UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Scenes/MRRehabilitation.unity");
        var menu = Object.FindFirstObjectByType<StartMenu>();
        foreach (float scale in new[]{menu.freeScale,menu.dockScale})
        {
            menu.transform.localScale = Vector3.one*scale;
            foreach (var button in menu.buttons)
            {
                button.Position(scale,0);
                var rest = button.rect.position;
                button.Position(scale,.02f);
                Assert.Less(Vector3.Distance(rest+menu.transform.forward*.008f,button.rect.position),.00001f);
                Assert.Less(Vector3.Distance(button.poke.transform.position,button.rect.position),.00001f);
                Assert.AreEqual(2048,button.label.font.atlasWidth);
                Assert.Greater(button.enamel.GetComponent<MeshFilter>().sharedMesh.bounds.size.z,14);
            }
        }
    }

    [Test]
    public void PairingQr_IsParsedForCloudAndLanPages_AndJunkIsRejected()
    {
        Assert.IsTrue(HeadsetQrScanner.TryParsePairing("https://mrrelay.aifree.win/?r=AbCdEfGhIjKlMn&k=123456", out var b, out var room, out var code));
        Assert.AreEqual("https://mrrelay.aifree.win", b); Assert.AreEqual("AbCdEfGhIjKlMn", room); Assert.AreEqual("123456", code);
        Assert.IsTrue(HeadsetQrScanner.TryParsePairing("http://192.168.31.231:8787/?k=654321", out b, out room, out code));
        Assert.IsNull(room, "LAN page"); Assert.AreEqual("654321", code);
        foreach (var junk in new[] { "", "hello", "https://x.dev/?r=AbCdEfGhIjKlMn", "https://x.dev/?r=short&k=123456", "https://x.dev/?r=AbCdEfGhIjKlMn&k=12345a", "ftp://x/?k=123456" })
            Assert.IsFalse(HeadsetQrScanner.TryParsePairing(junk, out _, out _, out _), junk);
    }

    [Test]
    public void LanPage_OffersItsCode_AndGetsControlWhenTheHeadsetScansIt()
    {
        var sent = new List<(int id, string json)>();
        var s = new RehabSession(new RehabSessionTests.FakeScene(), null, (id, j) => sent.Add((id, j)), "111111");
        s.OnOpened(1); s.OnOpened(2);
        s.OnText(1, "{\"type\":\"offer\",\"code\":\"222222\"}");
        s.OnText(2, "{\"type\":\"offer\",\"code\":\"333333\"}");
        Assert.AreEqual(-1, s.Controller, "an offer is not a pairing attempt");
        for (int i = 0; i < 10; i++) s.OnText(2, "{\"type\":\"offer\",\"code\":\"999999\"}");
        s.SetPairCode("222222");   // headset scanned page 1
        Assert.AreEqual(1, s.Controller);
        Assert.AreEqual("unpaired", s.RoleOf(2));
        StringAssert.Contains("\"role\":\"controller\"", sent[sent.Count - 1].json);
        // offers never lock pairing out
        s.OnOpened(3); s.OnText(3, "{\"type\":\"pair\",\"code\":\"222222\"}");
        Assert.AreEqual(3, s.Controller);
    }
}
