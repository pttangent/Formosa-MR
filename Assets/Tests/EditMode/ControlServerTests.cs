using System;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using Formosa.MR.RemoteControl;
using NUnit.Framework;

public class ControlServerTests
{
    ControlServer server;

    [SetUp] public void SetUp()
    {
        server = new ControlServer { HttpHandler = p => ControlServer.HttpResponse.Text(200, "text/html", "page:" + p) };
        server.Start(0);
    }

    [TearDown] public void TearDown() => server.Dispose();

    [Test]
    public void AcceptKey_MatchesRfc6455Example()
    {
        Assert.AreEqual("s3pPLMBiTxaQ9kYGzzhZRbK+xOo=", ControlServer.AcceptKey("dGhlIHNhbXBsZSBub25jZQ=="));
    }

    [Test]
    public void HttpGet_ReturnsHandlerBody()
    {
        using (var c = new TcpClient("127.0.0.1", server.Port))
        {
            var s = c.GetStream();
            var req = Encoding.ASCII.GetBytes("GET /?k=123456 HTTP/1.1\r\nHost: x\r\n\r\n");
            s.Write(req, 0, req.Length);
            var text = ReadAll(s);
            StringAssert.StartsWith("HTTP/1.1 200", text);
            StringAssert.EndsWith("page:/?k=123456", text);
        }
    }

    [Test]
    public void WebSocket_RoundTripsTextFrames()
    {
        using (var c = new TcpClient("127.0.0.1", server.Port))
        {
            var s = c.GetStream();
            s.ReadTimeout = 3000;
            var req = Encoding.ASCII.GetBytes("GET /ws HTTP/1.1\r\nHost: x\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Key: dGhlIHNhbXBsZSBub25jZQ==\r\nSec-WebSocket-Version: 13\r\n\r\n");
            s.Write(req, 0, req.Length);
            var head = ReadHead(s);
            StringAssert.StartsWith("HTTP/1.1 101", head);
            StringAssert.Contains("s3pPLMBiTxaQ9kYGzzhZRbK+xOo=", head);

            var opened = Next(ControlServer.EventKind.Opened);
            // client frames are masked; send a fragmented message to exercise reassembly
            WriteMasked(s, 0x1, false, Encoding.UTF8.GetBytes("{\"type\":"));
            WriteMasked(s, 0x0, true, Encoding.UTF8.GetBytes("\"ping\",\"note\":\"台灣\"}"));
            var text = Next(ControlServer.EventKind.Text);
            Assert.AreEqual(opened.ConnectionId, text.ConnectionId);
            Assert.AreEqual("{\"type\":\"ping\",\"note\":\"台灣\"}", text.Text);

            var big = new string('x', 70000);   // 64-bit length path
            Assert.IsTrue(server.SendText(opened.ConnectionId, big));
            Assert.AreEqual(big, ReadServerText(s));
            Assert.IsTrue(server.SendText(opened.ConnectionId, "hi"));
            Assert.AreEqual("hi", ReadServerText(s));
        }
        Next(ControlServer.EventKind.Closed);
    }

    ControlServer.Event Next(ControlServer.EventKind kind)
    {
        var until = DateTime.UtcNow.AddSeconds(3);
        while (DateTime.UtcNow < until)
        {
            if (server.Inbox.TryDequeue(out var e)) { if (e.Kind == kind) return e; }
            else Thread.Sleep(5);
        }
        Assert.Fail($"no {kind} event");
        return default;
    }

    static void WriteMasked(NetworkStream s, int op, bool fin, byte[] payload)
    {
        var mask = new byte[] { 0x12, 0x34, 0x56, 0x78 };
        var f = new System.Collections.Generic.List<byte> { (byte)((fin ? 0x80 : 0) | op) };
        if (payload.Length < 126) f.Add((byte)(0x80 | payload.Length));
        else { f.Add(0x80 | 126); f.Add((byte)(payload.Length >> 8)); f.Add((byte)payload.Length); }
        f.AddRange(mask);
        for (int i = 0; i < payload.Length; i++) f.Add((byte)(payload[i] ^ mask[i & 3]));
        s.Write(f.ToArray(), 0, f.Count);
    }

    static string ReadServerText(NetworkStream s)
    {
        var h = Exact(s, 2);
        Assert.AreEqual(0x81, h[0]);
        Assert.AreEqual(0, h[1] & 0x80, "server frames must not be masked");
        long len = h[1] & 0x7F;
        if (len == 126) { var e = Exact(s, 2); len = e[0] << 8 | e[1]; }
        else if (len == 127) { var e = Exact(s, 8); len = 0; foreach (var b in e) len = len << 8 | b; }
        return Encoding.UTF8.GetString(Exact(s, (int)len));
    }

    static byte[] Exact(NetworkStream s, int n)
    {
        var b = new byte[n]; int got = 0;
        while (got < n) { int r = s.Read(b, got, n - got); if (r <= 0) throw new Exception("eof"); got += r; }
        return b;
    }

    static string ReadHead(NetworkStream s)
    {
        var sb = new StringBuilder();
        while (!sb.ToString().EndsWith("\r\n\r\n")) sb.Append((char)s.ReadByte());
        return sb.ToString();
    }

    static string ReadAll(NetworkStream s)
    {
        var buf = new byte[4096]; var sb = new StringBuilder(); int n;
        while ((n = s.Read(buf, 0, buf.Length)) > 0) sb.Append(Encoding.UTF8.GetString(buf, 0, n));
        return sb.ToString();
    }
}
