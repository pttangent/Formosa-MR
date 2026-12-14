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
    /// Hosts the therapist session on the headset: runs the LAN server (serves the MR Control Web page) and, after the
    /// headset scans the QR shown on the therapist's page, joins that page's cloud-relay room (or, for a page served
    /// by this headset, hands control to it). Pushes state / preview frames to the paired therapist.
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
        [Tooltip("Accept QR codes for cloud-relay rooms (pages opened at RelayConfig.BaseUrl). Off = LAN pages only.")]
        public bool useRelay = true;

        ControlServer server;
        CloudRelay relay;
        public string RelayStatus => relay?.Status ?? "off";
        public bool Scanning { get; private set; }
        /// <summary>Waiting for, or connecting to, a therapist (the start menu shows ConnectMessage meanwhile).</summary>
        public bool Connecting => Scanning || relay != null || lanOffer;
        public string ConnectMessage { get; private set; } = "";
        /// <summary>Scanning again makes sense only while looking, or after the link failed.</summary>
        public bool CanRescan => !Scanning && (relay == null ? !lanOffer : relay.Status == "error");
        bool lanOffer;
        string lastScanned = "";
        readonly SystemQrTracker systemQr = new SystemQrTracker();
        /// <summary>A QR code the system tracker sees right now, with its real pose (for the viewfinder).</summary>
        public bool CodeInView { get; private set; }
        public SystemQrTracker.Code ViewCode { get; private set; }
        /// <summary>"" looking | "wrong" a QR that is not a pairing code | "ok" accepted.</summary>
        public string CodeState { get; private set; } = "";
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
            Debug.Log($"[SessionHost] MR Control Web (same Wi-Fi) at http://{LocalIp()}:{server.Port}/");
            scene.QTableDirectory = Path.Combine(Application.persistentDataPath, "qtables");
            scene.LayoutDirectory = Path.Combine(Application.persistentDataPath, "layouts");
            if (scene.bubbles)
            {
                var inv = System.Globalization.CultureInfo.InvariantCulture;
                scene.bubbles.BubbleEnded += (cell, o, k, r) =>
                {
                    var g = scene.bubbles.Grid.Coord(cell);
                    fileLog.Write("bubble", string.Format(inv,
                        "{{\"cell\":{0},\"x\":{1},\"y\":{2},\"z\":{3},\"result\":\"{4}\",\"K\":{5:0.###},\"m1\":{6:0.###},\"m2\":{7:0.###},\"m3\":{8:0.###},\"m4\":{9:0.###},\"seconds\":{10:0.##},\"path\":{11:0.###},\"peakSpeed\":{12:0.###},\"reward\":{13:0.###},\"policy\":\"{14}\",\"hand\":\"{15}\"}}",
                        cell, g.x, g.y, g.z, scene.bubbles.LastResult, o.K, k.m1, k.m2, k.m3, k.m4, k.duration, k.path, k.peak, r, scene.bubbles.Policy.Name, scene.bubbles.LastHand));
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

        // ------------------------------------------------------------ connecting to a therapist
        /// <summary>Standalone use from the in-headset menu: no therapist (drops any link being set up).</summary>
        public void StartLocal() => CancelTherapistScan();

        /// <summary>Turns on the passthrough camera and waits for the pairing QR on the therapist's page.</summary>
        public void BeginTherapistScan()
        {
            CancelTherapistScan();
            Scanning = true; lastScanned = ""; CodeState = ""; CodeInView = false;
            ConnectMessage = HeadsetQrScanner.Supported ? "把治療師畫面上的 QR 碼放進取景框" : "此裝置沒有頭顯相機（請在 Quest 上使用）";
            // Meta system QR tracking first (payload + pose); the camera decoder runs as a fallback.
            systemQr.Begin();
            Debug.Log($"[SessionHost] scan: system QR tracking supported={systemQr.Supported}");
            HeadsetQrScanner.Start();
        }

        public void CancelTherapistScan()
        {
            if (Scanning) HeadsetQrScanner.Stop();
            systemQr.End();
            Scanning = false; lanOffer = false; CodeInView = false; CodeState = "";
            relay?.Dispose(); relay = null;
            ConnectMessage = "";
        }

        /// <summary>Acts on scanned QR text (also the entry point for tests and adb debugging).</summary>
        public bool AcceptPairingQr(string text)
        {
            if (!HeadsetQrScanner.TryParsePairing(text, out var baseUrl, out var room, out var pairCode))
            {
                ConnectMessage = "這不是 MR Control Web 的配對 QR，請掃治療師網頁上的 QR";
                return false;
            }
            if (room != null && !useRelay) { ConnectMessage = "此頭顯已關閉雲端連線，請在同一 Wi-Fi 開啟頭顯網址"; return false; }
            session.SetPairCode(code = pairCode);
            if (room != null && relay != null && relay.Room == room && relay.Status != "error")
            {
                ConnectMessage = "已掃到 QR，正在透過雲端連線治療師…";
                return true;   // already joining this room
            }
            relay?.Dispose(); relay = null;
            if (room != null)
            {
                relay = new CloudRelay(baseUrl, room, CloudRelay.RoomSecret(room, pairCode));
                relay.Start();
                ConnectMessage = "已掃到 QR，正在透過雲端連線治療師…";
                Debug.Log($"[SessionHost] joining relay room {room} at {baseUrl}");
            }
            else
            {
                lanOffer = true;
                ConnectMessage = "已掃到 QR，等待治療師網頁（同一 Wi-Fi）…";
            }
            return true;
        }

        void PollScanner()
        {
            if (!Scanning) return;
            CodeInView = systemQr.TryNearest(scene ? scene.head : null, out var seen);
            if (CodeInView)
            {
                ViewCode = seen;
                if (!string.IsNullOrEmpty(seen.payload) && seen.payload != lastScanned)
                {
                    lastScanned = seen.payload;
                    Debug.Log("[SessionHost] system QR: " + (HeadsetQrScanner.TryParsePairing(seen.payload, out _, out _, out _) ? "pairing code" : "other code"));
                    if (AcceptPairingQr(seen.payload)) { FinishScan(); return; }
                    CodeState = "wrong";
                }
            }
            var st = HeadsetQrScanner.Status;
            if (st == "found")
            {
                var text = HeadsetQrScanner.Result;
                if (text != lastScanned)
                {
                    lastScanned = text;
                    if (AcceptPairingQr(text)) { FinishScan(); return; }
                    CodeState = "wrong";
                }
                HeadsetQrScanner.Start();   // not ours: keep looking
            }
            else if (st == "permission") ConnectMessage = "請允許「頭顯相機」權限，才能掃描治療師的 QR 碼";
            else if (st == "no_camera" || st == "error") ConnectMessage = $"無法開啟頭顯相機（{HeadsetQrScanner.Error}）。需要 Quest 3／3S、Horizon OS v74 以上";
        }

        void FinishScan()
        {
            Scanning = false; CodeState = "ok";
            HeadsetQrScanner.Stop();
            systemQr.End();
        }

        void UpdateConnectMessage()
        {
            if (relay == null || session.Controller >= 0) return;
            ConnectMessage = relay.Status == "online" ? "已連上雲端，等待治療師網頁…"
                : relay.Status == "error" ? $"雲端無法連線（{relay.LastError}），請確認頭顯可以上網" : "正在透過雲端連線治療師…";
        }

        void OnDestroy()
        {
            if (Scanning) HeadsetQrScanner.Stop();
            systemQr.End();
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
            PollScanner();
            UpdateConnectMessage();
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
