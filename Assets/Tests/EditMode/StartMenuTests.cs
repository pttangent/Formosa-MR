using System.Collections.Generic;
using Formosa.MR.Rehabilitation;
using Formosa.MR.RemoteControl;
using NUnit.Framework;
using UnityEngine;

public class StartMenuTests
{
    static readonly List<Rect> Buttons = new List<Rect> { new Rect(-0.1f, -0.05f, 0.08f, 0.1f), new Rect(0.02f, -0.05f, 0.08f, 0.1f) };

    [Test]
    public void Poke_PressesOnlyWhenTheFingertipCrossesTheSurfaceInsideAButton()
    {
        var p = new PokeDetector();
        Vector3?[] Tip(float x, float z) => new Vector3?[] { null, new Vector3(x, 0, z) };
        Assert.AreEqual(-1, p.Update(0f, Tip(0.06f, 0.10f), Buttons, out var hover)); Assert.AreEqual(-1, hover, "too far to hover");
        Assert.AreEqual(-1, p.Update(0.1f, Tip(0.06f, 0.04f), Buttons, out hover)); Assert.AreEqual(1, hover);
        Assert.AreEqual(1, p.Update(0.2f, Tip(0.06f, 0.0f), Buttons, out _), "tip crossed the surface over button 1");
        Assert.AreEqual(-1, p.Update(0.3f, Tip(0.06f, -0.01f), Buttons, out _), "no repeat while pushed in");
        // pull back and press again before the cooldown: ignored; after it: pressed
        p.Update(0.4f, Tip(0.06f, 0.05f), Buttons, out _);
        Assert.AreEqual(-1, p.Update(0.5f, Tip(0.06f, 0.0f), Buttons, out _));
        p.Update(1.0f, Tip(-0.06f, 0.05f), Buttons, out _);
        Assert.AreEqual(0, p.Update(1.3f, Tip(-0.06f, 0.0f), Buttons, out _));
        // arriving from behind the panel, or beside a button, is not a press
        var q = new PokeDetector();
        q.Update(0f, Tip(0.06f, -0.03f), Buttons, out _);
        Assert.AreEqual(-1, q.Update(0.1f, Tip(0.06f, 0.0f), Buttons, out _));
        q.Update(1f, Tip(0.5f, 0.05f), Buttons, out _);
        Assert.AreEqual(-1, q.Update(1.1f, Tip(0.5f, 0.0f), Buttons, out _));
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
