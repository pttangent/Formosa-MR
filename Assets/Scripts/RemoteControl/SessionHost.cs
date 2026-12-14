using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Formosa.MR.Rehabilitation;
using UnityEngine;
using UnityEngine.Rendering;

namespace Formosa.MR.RemoteControl
{
    /// <summary>
    /// Hosts the therapist session on the headset: starts the LAN server, serves the MR Control Web page,
    /// shows the pairing QR (http://&lt;quest-ip&gt;:8787/?k=CODE) and pushes state / preview frames to paired phones.
    /// </summary>
    public sealed class SessionHost : MonoBehaviour
    {
        public const int DefaultPort = 8787;
        public int port = DefaultPort;
        public RehabSceneController scene;
        public PatientDisplay display;
        public Camera previewCamera;            // renders the virtual layer only (passthrough is composited by the OS)
        public float stateInterval = 0.2f;
        public float previewInterval = 0.2f;
        [Tooltip("Cloud relay base URL; empty = RelayConfig.BaseUrl. Set useRelay false for LAN-only sites.")]
        public string relayBaseUrl = "";
        public bool useRelay = true;

        ControlServer server;
        CloudRelay relay;
        public string CloudUrl { get; private set; }
        public string RelayStatus => relay?.Status ?? "off";
        RehabSession session;
        SessionFileLog fileLog;
        volatile string code = "";
        string sessionDir;
        float nextState, nextPreview;
        bool frameInFlight;
        RenderTexture previewRt;

        public string Url { get; private set; }
        public RehabSession Session => session;

        void Start()
        {
            sessionDir = Path.Combine(Application.persistentDataPath, "sessions");
            fileLog = new SessionFileLog(sessionDir);
            server = new ControlServer { HttpHandler = HandleHttp };
            session = new RehabSession(scene, fileLog, SendText);
            code = session.PairCode;
            try { server.Start(port); }
            catch (Exception e) { Debug.LogError($"[SessionHost] cannot listen on {port}: {e.Message}"); server.Start(0); }
            Url = $"http://{LocalIp()}:{server.Port}/?k={code}";
            Debug.Log($"[SessionHost] MR Control Web at {Url}");
            if (useRelay)
            {
                var b = string.IsNullOrEmpty(relayBaseUrl) ? RelayConfig.BaseUrl : relayBaseUrl;
                relay = new CloudRelay(b, CloudRelay.NewToken(14), CloudRelay.NewToken(24));
                relay.Start();
                CloudUrl = CloudRelay.PageUrl(b, relay.Room, code);
                Debug.Log($"[SessionHost] MR Control Web (cloud) at {CloudUrl}");
            }
            if (display) display.ShowPairing(Url, code, CloudUrl);
            scene.QTableDirectory = Path.Combine(Application.persistentDataPath, "qtables");
            scene.LayoutDirectory = Path.Combine(Application.persistentDataPath, "layouts");
            if (scene.bubbles)
            {
                var inv = System.Globalization.CultureInfo.InvariantCulture;
                scene.bubbles.BubbleEnded += (cell, o, k, r) =>
                {
                    var g = scene.bubbles.Grid.Coord(cell);
                    fileLog.Write("bubble", string.Format(inv,
                        "{{\"cell\":{0},\"x\":{1},\"y\":{2},\"z\":{3},\"result\":\"{4}\",\"K\":{5:0.###},\"m1\":{6:0.###},\"m2\":{7:0.###},\"m3\":{8:0.###},\"m4\":{9:0.###},\"seconds\":{10:0.##},\"path\":{11:0.###},\"peakSpeed\":{12:0.###},\"reward\":{13:0.###},\"policy\":\"{14}\"}}",
                        cell, g.x, g.y, g.z, scene.bubbles.LastResult, o.K, k.m1, k.m2, k.m3, k.m4, k.duration, k.path, k.peak, r, scene.bubbles.Policy.Name));
                };
                scene.bubbles.Finished += () => fileLog.Write("task.stop", $"{{\"kind\":\"bubbles\",\"bubbles\":{scene.bubbles.Done},\"popped\":{scene.bubbles.Popped},\"reason\":\"complete\"}}");
            }
            scene.GrabChanged += (g, objectId, grabbed) =>
                fileLog.Write(grabbed ? "grab" : "release", $"{{\"hand\":\"{g.side.ToString().ToLowerInvariant()}\",\"object\":{objectId},\"mode\":\"{g.Mode}\"}}");
            if (previewCamera)
            {
                previewRt = new RenderTexture(640, 360, 16, RenderTextureFormat.ARGB32);
                previewCamera.targetTexture = previewRt;
                previewCamera.enabled = false;
            }
        }

        void OnDestroy()
        {
            relay?.Dispose();
            if (scene != null && scene.View == "headset") HeadsetCapture.Stop();
            server?.Dispose();
            if (previewRt) previewRt.Release();
        }

        void Drain(System.Collections.Concurrent.ConcurrentQueue<ControlServer.Event> q)
        {
            while (q.TryDequeue(out var e))
            {
                switch (e.Kind)
                {
                    case ControlServer.EventKind.Opened: session.OnOpened(e.ConnectionId); break;
                    case ControlServer.EventKind.Text: session.OnText(e.ConnectionId, e.Text); break;
                    case ControlServer.EventKind.Closed: session.OnClosed(e.ConnectionId); break;
                }
            }
        }

        void SendText(int id, string json) { if (CloudRelay.IsRelayId(id)) relay?.SendText(id, json); else server.SendText(id, json); }
        void SendBinary(int id, byte[] data) { if (CloudRelay.IsRelayId(id)) relay?.SendBinary(id, data); else server.SendBinary(id, data); }

        void Update()
        {
            Drain(server.Inbox);
            if (relay != null) Drain(relay.Inbox);
            if (display) display.SetCloud(relay == null ? "" : relay.Status);
            if (Time.unscaledTime >= nextState)
            {
                nextState = Time.unscaledTime + stateInterval;
                foreach (var id in session.PairedConnections().ToArray())
                {
                    var json = session.StateFor(id);
                    if (json != null) SendText(id, json);
                }
            }
            bool anyone = session.PairedConnections().Any();
            // headset view: MediaProjection frames (passthrough + virtual), pulled when new
            if (scene.View == "headset" && anyone)
            {
                var jpg = HeadsetCapture.TakeNewFrame();
                if (jpg != null) foreach (var id in session.PairedConnections()) SendBinary(id, jpg);
            }
            // virtual layer only: preview camera readback (works in the Editor and as a fallback)
            bool wantPreview = scene.View == "virtual" && previewCamera && anyone;
            if (previewCamera) previewCamera.enabled = wantPreview;
            if (wantPreview && !frameInFlight && Time.unscaledTime >= nextPreview)
            {
                nextPreview = Time.unscaledTime + previewInterval;
                frameInFlight = true;
                AsyncGPUReadback.Request(previewRt, 0, TextureFormat.RGBA32, OnFrame);
            }
        }

        void OnFrame(AsyncGPUReadbackRequest req)
        {
            if (req.hasError || server == null) { frameInFlight = false; return; }
            var raw = req.GetData<byte>().ToArray();
            int w = req.width, h = req.height;
            var targets = session.PairedConnections().ToArray();
            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    var jpg = ImageConversion.EncodeArrayToJPG(raw, UnityEngine.Experimental.Rendering.GraphicsFormat.R8G8B8A8_UNorm, (uint)w, (uint)h, 0, 60);
                    foreach (var id in targets) SendBinary(id, jpg);
                }
                catch { /* encoder unavailable */ }
                frameInFlight = false;
            });
        }

        // ------------------------------------------------------------ HTTP (server thread)
        ControlServer.HttpResponse HandleHttp(string path)
        {
            var q = path.IndexOf('?');
            var route = q >= 0 ? path.Substring(0, q) : path;
            var query = q >= 0 ? path.Substring(q + 1) : "";
            if (route == "/" || route == "/index.html")
                return new ControlServer.HttpResponse { Status = 200, ContentType = "text/html; charset=utf-8", Body = Encoding.UTF8.GetBytes(WebPage) };
            if (route == "/sessions" || route.StartsWith("/sessions/"))
            {
                if (Param(query, "k") != code) return ControlServer.HttpResponse.Text(403, "text/plain", "pairing code required");
                if (route == "/sessions")
                {
                    var files = Directory.Exists(sessionDir) ? Directory.GetFiles(sessionDir, "*.jsonl").Select(Path.GetFileName).OrderByDescending(n => n).ToArray() : new string[0];
                    return ControlServer.HttpResponse.Text(200, "application/json", "[" + string.Join(",", files.Select(RehabSession.Quote)) + "]");
                }
                var name = Uri.UnescapeDataString(route.Substring("/sessions/".Length));
                if (name.Contains("/") || name.Contains("\\") || name.Contains("..") || !name.EndsWith(".jsonl")) return ControlServer.HttpResponse.Text(404, "text/plain", "not found");
                var file = Path.Combine(sessionDir, name);
                if (!File.Exists(file)) return ControlServer.HttpResponse.Text(404, "text/plain", "not found");
                return new ControlServer.HttpResponse { Status = 200, ContentType = "application/x-ndjson; charset=utf-8", Body = File.ReadAllBytes(file) };
            }
            return ControlServer.HttpResponse.Text(404, "text/plain", "not found");
        }

        string webPage;
        string WebPage => webPage ?? "";   // loaded on the main thread in Awake

        void Awake()
        {
            var asset = Resources.Load<TextAsset>("ControlWeb/index");
            webPage = asset ? asset.text : "<h1>MR Control Web missing</h1>";
        }

        static string Param(string query, string key)
        {
            foreach (var part in query.Split('&'))
            {
                var kv = part.Split('=');
                if (kv.Length == 2 && kv[0] == key) return Uri.UnescapeDataString(kv[1]);
            }
            return "";
        }

        /// <summary>The headset's Wi-Fi IPv4 (no packets are sent: a UDP "connect" only picks the outgoing interface).</summary>
        public static string LocalIp()
        {
            try
            {
                using (var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
                {
                    s.Connect("10.255.255.255", 1);
                    var ip = ((IPEndPoint)s.LocalEndPoint).Address.ToString();
                    if (ip != "0.0.0.0") return ip;
                }
            }
            catch { /* no route */ }
            try
            {
                foreach (var a in Dns.GetHostEntry(Dns.GetHostName()).AddressList)
                    if (a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a)) return a.ToString();
            }
            catch { /* no dns */ }
            return "127.0.0.1";
        }
    }
}
