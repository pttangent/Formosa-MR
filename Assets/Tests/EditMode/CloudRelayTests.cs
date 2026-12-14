using Formosa.MR.RemoteControl;
using NUnit.Framework;

public class CloudRelayTests
{
    [Test]
    public void Envelopes_BecomeConnectionEvents_InTheRelayIdRange()
    {
        var r = new CloudRelay("https://relay.example", "RoomRoomRoom12", "secretsecretsecret123");
        Assert.AreEqual("wss://relay.example/ws/RoomRoomRoom12", r.HostUrl);
        r.Handle("{\"c\":3,\"t\":\"open\"}");
        r.Handle("{\"c\":3,\"t\":\"msg\",\"d\":\"{\\\"type\\\":\\\"pair\\\",\\\"code\\\":\\\"123456\\\"}\"}");
        r.Handle("{\"c\":3,\"t\":\"close\"}");
        r.Handle("not json");
        r.Handle("{\"c\":0,\"t\":\"open\"}");   // ids start at 1
        Assert.IsTrue(r.Inbox.TryDequeue(out var a)); Assert.AreEqual(ControlServer.EventKind.Opened, a.Kind);
        Assert.AreEqual(CloudRelay.IdBase + 3, a.ConnectionId);
        Assert.IsTrue(CloudRelay.IsRelayId(a.ConnectionId));
        Assert.IsTrue(r.Inbox.TryDequeue(out var b)); Assert.AreEqual("{\"type\":\"pair\",\"code\":\"123456\"}", b.Text);
        Assert.IsTrue(r.Inbox.TryDequeue(out var c)); Assert.AreEqual(ControlServer.EventKind.Closed, c.Kind);
        Assert.IsFalse(r.Inbox.TryDequeue(out _));
    }

    [Test]
    public void LanIds_AreNotRelayIds_AndTokensAreUnguessableAlnum()
    {
        Assert.IsFalse(CloudRelay.IsRelayId(1));
        var t1 = CloudRelay.NewToken(14); var t2 = CloudRelay.NewToken(14);
        Assert.AreEqual(14, t1.Length); Assert.AreNotEqual(t1, t2);
        StringAssert.IsMatch("^[A-Za-z0-9]{14}$", t1);   // relay accepts [A-Za-z0-9]{10,32}
        Assert.AreEqual("https://x.dev/?r=ABC&k=123456", CloudRelay.PageUrl("https://x.dev/", "ABC", "123456"));
    }

    [Test]
    public void PairingQr_FitsTheCloudUrl()
    {
        var url = CloudRelay.PageUrl(RelayConfig.BaseUrl, CloudRelay.NewToken(14), "123456");
        var m = QrEncoder.Encode(url);
        Assert.LessOrEqual(m.GetLength(0), 10 * 4 + 17);
    }
    [Test]
    public void RoomSecretComesFromTheQrSoAnyRescanRejoins()
    {
        var a=CloudRelay.RoomSecret("fwCVK4zzYk3qXV","123456");
        Assert.AreEqual(a,CloudRelay.RoomSecret("fwCVK4zzYk3qXV","123456"));
        Assert.AreNotEqual(a,CloudRelay.RoomSecret("fwCVK4zzYk3qXV","123457"));
        Assert.AreNotEqual(a,CloudRelay.RoomSecret("fwCVK4zzYk3qXW","123456"));
        Assert.AreEqual(40,a.Length);
    }
}
