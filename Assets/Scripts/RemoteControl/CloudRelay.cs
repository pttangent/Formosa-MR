using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace Formosa.MR.RemoteControl
{
    /// <summary>
    /// The headset's outbound link to the cloud relay (relay/src/worker.js). Therapist pages anywhere on the internet
    /// join the same room; each appears here as a connection id ≥ <see cref="IdBase"/> with the same Opened / Text /
    /// Closed events as a LAN WebSocket, so <see cref="RehabSession"/> treats both alike (pairing code included).
    /// Reconnects by itself with back-off; on loss, every relayed connection is reported closed.
    /// </summary>
    public sealed class CloudRelay : IDisposable
    {
        public const int IdBase = 1 << 20;

        [Serializable] class Envelope { public int c; public string t = ""; public string d = ""; }

        public readonly ConcurrentQueue<ControlServer.Event> Inbox = new ConcurrentQueue<ControlServer.Event>();
        public string Status { get; private set; } = "off";   // off | connecting | online | error
        public string LastError { get; private set; } = "";
        public readonly string Room, HostUrl;

        readonly string secret;
        readonly ConcurrentQueue<(bool binary, byte[] data)> outbox = new ConcurrentQueue<(bool, byte[])>();
        readonly SemaphoreSlim pending = new SemaphoreSlim(0);
        readonly HashSet<int> known = new HashSet<int>();
        int queuedBinary;
        CancellationTokenSource cts;

        public CloudRelay(string baseUrl, string room, string secret)
        {
            Room = room; this.secret = secret;
            var b = baseUrl.TrimEnd('/');
            HostUrl = (b.StartsWith("https://") ? "wss://" + b.Substring(8) : b.StartsWith("http://") ? "ws://" + b.Substring(7) : b) + $"/ws/{room}";
        }

        /// <summary>Page URL a therapist opens (the QR code).</summary>
        public static string PageUrl(string baseUrl, string room, string code) => $"{baseUrl.TrimEnd('/')}/?r={room}&k={code}";

        /// <summary>
        /// Host secret for a room, derived from the pairing QR (room + code). A room belongs to the first host
        /// that joins it, and every later join must present the same secret: deriving it from the QR lets a
        /// rescan, a restart, a reinstall or a replacement headset rejoin, while a host without the QR cannot.
        /// </summary>
        public static string RoomSecret(string room, string code)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
            {
                var hash = sha.ComputeHash(Encoding.UTF8.GetBytes($"formosa-mr-relay/{room}/{code}"));
                var sb = new StringBuilder(40);
                for (int i = 0; i < 20; i++) sb.Append(hash[i].ToString("x2"));
                return sb.ToString();
            }
        }

        public static string NewToken(int length)
        {
            const string abc = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789";
            var bytes = new byte[length];
            using (var rng = System.Security.Cryptography.RandomNumberGenerator.Create()) rng.GetBytes(bytes);
            var sb = new StringBuilder(length);
            foreach (var b in bytes) sb.Append(abc[b % abc.Length]);
            return sb.ToString();
        }

        public void Start()
        {
            if (cts != null) return;
            cts = new CancellationTokenSource();
            Task.Run(() => Loop(cts.Token));
        }

        public void Dispose()
        {
            cts?.Cancel();
            pending.Release();
        }

        public static bool IsRelayId(int id) => id >= IdBase;

        public void SendText(int id, string json)
        {
            if (Status != "online") return;
            var env = JsonUtility.ToJson(new Envelope { c = id - IdBase, d = json });
            outbox.Enqueue((false, Encoding.UTF8.GetBytes(env)));
            pending.Release();
        }

        /// <summary>Preview frames are dropped while the uplink is behind (they are replaced by newer ones anyway).</summary>
        public bool SendBinary(int id, byte[] data)
        {
            if (Status != "online" || Volatile.Read(ref queuedBinary) >= 2) return false;
            var framed = new byte[data.Length + 4];
            int c = id - IdBase;
            framed[0] = (byte)(c >> 24); framed[1] = (byte)(c >> 16); framed[2] = (byte)(c >> 8); framed[3] = (byte)c;
            Buffer.BlockCopy(data, 0, framed, 4, data.Length);
            Interlocked.Increment(ref queuedBinary);
            outbox.Enqueue((true, framed));
            pending.Release();
            return true;
        }

        async Task Loop(CancellationToken token)
        {
            int backoff = 1000;
            while (!token.IsCancellationRequested)
            {
                using (var ws = new ClientWebSocket())
                {
                    try
                    {
                        Status = "connecting";
                        ws.Options.KeepAliveInterval = TimeSpan.FromSeconds(20);
                        await ws.ConnectAsync(new Uri($"{HostUrl}?role=host&secret={secret}"), token);
                        Status = "online"; LastError = ""; backoff = 1000;
                        UnityEngine.Debug.Log($"[CloudRelay] online in room {Room}");
                        var send = SendLoop(ws, token);
                        await ReceiveLoop(ws, token);
                        await Task.WhenAny(send, Task.Delay(100));
                    }
                    catch (Exception e) when (!token.IsCancellationRequested)
                    {
                        LastError = e.InnerException != null ? e.Message + " / " + e.InnerException.Message : e.Message;
                        UnityEngine.Debug.LogWarning($"[CloudRelay] room {Room}: {e.GetType().Name}: {LastError}");
                    }
                    catch { /* shutting down */ }
                }
                Status = token.IsCancellationRequested ? "off" : "error";
                DropAll();
                if (token.IsCancellationRequested) break;
                try { await Task.Delay(backoff, token); } catch { break; }
                backoff = Math.Min(backoff * 2, 30000);
            }
        }

        void DropAll()
        {
            lock (known)
            {
                foreach (var id in known) Inbox.Enqueue(new ControlServer.Event { Kind = ControlServer.EventKind.Closed, ConnectionId = id, Remote = "relay" });
                known.Clear();
            }
            while (outbox.TryDequeue(out _)) { }
            Interlocked.Exchange(ref queuedBinary, 0);
        }

        async Task SendLoop(ClientWebSocket ws, CancellationToken token)
        {
            while (ws.State == WebSocketState.Open && !token.IsCancellationRequested)
            {
                await pending.WaitAsync(token);
                while (outbox.TryDequeue(out var m))
                {
                    if (m.binary) Interlocked.Decrement(ref queuedBinary);
                    if (ws.State != WebSocketState.Open) return;
                    await ws.SendAsync(new ArraySegment<byte>(m.data), m.binary ? WebSocketMessageType.Binary : WebSocketMessageType.Text, true, token);
                }
            }
        }

        async Task ReceiveLoop(ClientWebSocket ws, CancellationToken token)
        {
            var buf = new byte[64 * 1024];
            var msg = new System.IO.MemoryStream();
            while (ws.State == WebSocketState.Open && !token.IsCancellationRequested)
            {
                var r = await ws.ReceiveAsync(new ArraySegment<byte>(buf), token);
                if (r.MessageType == WebSocketMessageType.Close) { try { await ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None); } catch { } return; }
                msg.Write(buf, 0, r.Count);
                if (msg.Length > 1 << 20) { msg.SetLength(0); continue; }
                if (!r.EndOfMessage) continue;
                if (r.MessageType == WebSocketMessageType.Text) Handle(Encoding.UTF8.GetString(msg.ToArray()));
                msg.SetLength(0);
            }
        }

        /// <summary>Relay envelope → connection event (public for tests).</summary>
        public void Handle(string text)
        {
            Envelope e;
            try { e = JsonUtility.FromJson<Envelope>(text); } catch { return; }
            if (e == null || e.c <= 0) return;
            int id = IdBase + e.c;
            switch (e.t)
            {
                case "open":
                    lock (known) known.Add(id);
                    Inbox.Enqueue(new ControlServer.Event { Kind = ControlServer.EventKind.Opened, ConnectionId = id, Remote = "relay" });
                    break;
                case "msg":
                    Inbox.Enqueue(new ControlServer.Event { Kind = ControlServer.EventKind.Text, ConnectionId = id, Text = e.d, Remote = "relay" });
                    break;
                case "close":
                    lock (known) known.Remove(id);
                    Inbox.Enqueue(new ControlServer.Event { Kind = ControlServer.EventKind.Closed, ConnectionId = id, Remote = "relay" });
                    break;
            }
        }
    }
}
