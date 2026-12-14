using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace Formosa.MR.RemoteControl
{
    /// <summary>
    /// Tiny LAN HTTP + WebSocket server hosted by the headset (no PC, no internet needed).
    ///  - GET requests are answered by <see cref="HttpHandler"/> (serves the MR Control Web page and session exports).
    ///  - "/ws" upgrades to a WebSocket; text frames arrive on <see cref="Inbox"/> for the main thread to drain.
    /// All socket I/O runs on background threads; each connection has its own writer thread and a bounded send queue,
    /// so a slow phone never blocks the Unity main thread.
    /// </summary>
    public sealed class ControlServer : IDisposable
    {
        public struct HttpResponse
        {
            public int Status; public string ContentType; public byte[] Body;
            public static HttpResponse Text(int status, string contentType, string body) =>
                new HttpResponse { Status = status, ContentType = contentType, Body = Encoding.UTF8.GetBytes(body) };
        }

        public enum EventKind { Opened, Text, Closed }
        public struct Event { public EventKind Kind; public int ConnectionId; public string Text; public string Remote; }

        /// <summary>Called on a server thread: (path incl. query) -> response. Must be thread-safe.</summary>
        public Func<string, HttpResponse> HttpHandler;
        public readonly ConcurrentQueue<Event> Inbox = new ConcurrentQueue<Event>();
        public int Port { get; private set; }
        public bool Running => listener != null;

        TcpListener listener;
        Thread acceptThread;
        int nextId;
        readonly ConcurrentDictionary<int, Connection> connections = new ConcurrentDictionary<int, Connection>();

        public void Start(int port)
        {
            listener = new TcpListener(IPAddress.Any, port);
            listener.Start();
            Port = ((IPEndPoint)listener.LocalEndpoint).Port;
            acceptThread = new Thread(AcceptLoop) { IsBackground = true, Name = "ControlServer.accept" };
            acceptThread.Start();
        }

        public void Dispose()
        {
            var l = listener; listener = null;
            try { l?.Stop(); } catch { /* stopped */ }
            foreach (var c in connections.Values) c.Close();
            connections.Clear();
        }

        public IEnumerable<int> ConnectionIds => connections.Keys;

        /// <summary>Queue a text frame. Returns false if the connection is gone.</summary>
        public bool SendText(int id, string text) =>
            connections.TryGetValue(id, out var c) && c.Enqueue(0x1, Encoding.UTF8.GetBytes(text), droppable: false);

        /// <summary>Queue a binary frame; dropped (returns false) when that peer is already behind.</summary>
        public bool SendBinary(int id, byte[] data) =>
            connections.TryGetValue(id, out var c) && c.Enqueue(0x2, data, droppable: true);

        public void Close(int id) { if (connections.TryGetValue(id, out var c)) c.Close(); }

        void AcceptLoop()
        {
            while (listener != null)
            {
                TcpClient client;
                try { client = listener.AcceptTcpClient(); }
                catch { break; }
                client.NoDelay = true;
                var t = new Thread(() => Serve(client)) { IsBackground = true, Name = "ControlServer.conn" };
                t.Start();
            }
        }

        void Serve(TcpClient client)
        {
            string remote = (client.Client.RemoteEndPoint as IPEndPoint)?.Address.ToString() ?? "?";
            try
            {
                client.ReceiveTimeout = 15000;
                var stream = client.GetStream();
                var head = ReadHead(stream);
                if (head == null) { client.Close(); return; }
                var lines = head.Split(new[] { "\r\n" }, StringSplitOptions.None);
                var reqLine = lines[0].Split(' ');
                if (reqLine.Length < 2) { client.Close(); return; }
                var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 1; i < lines.Length; i++)
                {
                    int c = lines[i].IndexOf(':');
                    if (c > 0) headers[lines[i].Substring(0, c).Trim()] = lines[i].Substring(c + 1).Trim();
                }
                string path = reqLine[1];
                bool upgrade = headers.TryGetValue("Upgrade", out var up) && up.Equals("websocket", StringComparison.OrdinalIgnoreCase);
                if (upgrade && path.StartsWith("/ws") && headers.TryGetValue("Sec-WebSocket-Key", out var key))
                {
                    var accept = AcceptKey(key);
                    var resp = "HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: " + accept + "\r\n\r\n";
                    var b = Encoding.ASCII.GetBytes(resp);
                    stream.Write(b, 0, b.Length);
                    client.ReceiveTimeout = 0;
                    RunWebSocket(client, stream, remote);
                    return;
                }
                HttpResponse r;
                if (reqLine[0] != "GET") r = HttpResponse.Text(405, "text/plain", "method not allowed");
                else
                {
                    try { r = HttpHandler != null ? HttpHandler(path) : HttpResponse.Text(404, "text/plain", "not found"); }
                    catch (Exception e) { r = HttpResponse.Text(500, "text/plain", e.Message); }
                }
                var body = r.Body ?? new byte[0];
                var h = Encoding.ASCII.GetBytes($"HTTP/1.1 {r.Status} {Reason(r.Status)}\r\nContent-Type: {r.ContentType}\r\nContent-Length: {body.Length}\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n");
                stream.Write(h, 0, h.Length);
                stream.Write(body, 0, body.Length);
                stream.Flush();
                client.Close();
            }
            catch { try { client.Close(); } catch { /* closed */ } }
        }

        static string Reason(int s) => s == 200 ? "OK" : s == 404 ? "Not Found" : s == 403 ? "Forbidden" : s == 405 ? "Method Not Allowed" : "Error";

        public static string AcceptKey(string key)
        {
            using (var sha = SHA1.Create())
                return Convert.ToBase64String(sha.ComputeHash(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
        }

        static string ReadHead(Stream s)
        {
            var sb = new StringBuilder();
            while (sb.Length < 16384)
            {
                int b = s.ReadByte();
                if (b < 0) return null;
                sb.Append((char)b);
                int n = sb.Length;
                if (n >= 4 && sb[n - 4] == '\r' && sb[n - 3] == '\n' && sb[n - 2] == '\r' && sb[n - 1] == '\n') return sb.ToString(0, n - 4);
            }
            return null;
        }

        void RunWebSocket(TcpClient client, NetworkStream stream, string remote)
        {
            int id = Interlocked.Increment(ref nextId);
            var conn = new Connection(client, stream);
            connections[id] = conn;
            Inbox.Enqueue(new Event { Kind = EventKind.Opened, ConnectionId = id, Remote = remote });
            try
            {
                var message = new MemoryStream();
                int messageOp = 0;
                while (true)
                {
                    if (!ReadFrame(stream, out bool fin, out int op, out byte[] payload)) break;
                    if (op == 0x8) { conn.Enqueue(0x8, new byte[0], false); break; }
                    if (op == 0x9) { conn.Enqueue(0xA, payload, false); continue; }
                    if (op == 0xA) continue;
                    if (op != 0) { messageOp = op; message.SetLength(0); }
                    message.Write(payload, 0, payload.Length);
                    if (message.Length > 1 << 20) break;    // control messages are small
                    if (fin && messageOp == 0x1)
                        Inbox.Enqueue(new Event { Kind = EventKind.Text, ConnectionId = id, Text = Encoding.UTF8.GetString(message.ToArray()), Remote = remote });
                }
            }
            catch { /* dropped */ }
            connections.TryRemove(id, out _);
            conn.Close();
            Inbox.Enqueue(new Event { Kind = EventKind.Closed, ConnectionId = id, Remote = remote });
        }

        static bool ReadExact(Stream s, byte[] buf, int len)
        {
            int got = 0;
            while (got < len) { int n = s.Read(buf, got, len - got); if (n <= 0) return false; got += n; }
            return true;
        }

        static bool ReadFrame(Stream s, out bool fin, out int op, out byte[] payload)
        {
            fin = false; op = 0; payload = null;
            var hdr = new byte[8];
            if (!ReadExact(s, hdr, 2)) return false;
            fin = (hdr[0] & 0x80) != 0; op = hdr[0] & 0x0F;
            bool masked = (hdr[1] & 0x80) != 0;
            long len = hdr[1] & 0x7F;
            if (len == 126) { if (!ReadExact(s, hdr, 2)) return false; len = hdr[0] << 8 | hdr[1]; }
            else if (len == 127)
            {
                if (!ReadExact(s, hdr, 8)) return false;
                len = 0; for (int i = 0; i < 8; i++) len = len << 8 | hdr[i];
            }
            if (len < 0 || len > 1 << 20) return false;
            var mask = new byte[4];
            if (masked && !ReadExact(s, mask, 4)) return false;
            payload = new byte[len];
            if (!ReadExact(s, payload, (int)len)) return false;
            if (masked) for (int i = 0; i < payload.Length; i++) payload[i] ^= mask[i & 3];
            return true;
        }

        public static byte[] BuildFrame(int op, byte[] payload)
        {
            int n = payload.Length;
            int hl = n < 126 ? 2 : n <= 0xFFFF ? 4 : 10;
            var f = new byte[hl + n];
            f[0] = (byte)(0x80 | op);
            if (n < 126) f[1] = (byte)n;
            else if (n <= 0xFFFF) { f[1] = 126; f[2] = (byte)(n >> 8); f[3] = (byte)n; }
            else { f[1] = 127; for (int i = 0; i < 8; i++) f[9 - i] = (byte)((long)n >> (8 * i)); }
            Buffer.BlockCopy(payload, 0, f, hl, n);
            return f;
        }

        sealed class Connection
        {
            readonly TcpClient client;
            readonly NetworkStream stream;
            readonly BlockingCollection<byte[]> queue = new BlockingCollection<byte[]>(256);
            int pendingBinary;
            volatile bool closed;

            public Connection(TcpClient c, NetworkStream s)
            {
                client = c; stream = s;
                new Thread(WriteLoop) { IsBackground = true, Name = "ControlServer.write" }.Start();
            }

            public bool Enqueue(int op, byte[] payload, bool droppable)
            {
                if (closed) return false;
                if (droppable)
                {
                    if (Volatile.Read(ref pendingBinary) >= 2) return false;   // peer is behind: skip this preview frame
                    Interlocked.Increment(ref pendingBinary);
                }
                var frame = BuildFrame(op, payload);
                if (droppable) frame = Tag(frame);
                return queue.TryAdd(frame);
            }

            // binary frames are marked so the writer can count them down; the marker byte is stripped before sending
            static byte[] Tag(byte[] f) { var t = new byte[f.Length + 1]; t[0] = 1; Buffer.BlockCopy(f, 0, t, 1, f.Length); return t; }

            void WriteLoop()
            {
                try
                {
                    foreach (var item in queue.GetConsumingEnumerable())
                    {
                        bool isTagged = item[0] == 1;   // real frames start with 0x8?, never 0x01
                        int offset = isTagged ? 1 : 0;
                        stream.Write(item, offset, item.Length - offset);
                        if (isTagged) Interlocked.Decrement(ref pendingBinary);
                        if ((item[offset] & 0x0F) == 0x8) break;
                    }
                }
                catch { /* socket gone */ }
                Close();
            }

            public void Close()
            {
                if (closed) return;
                closed = true;
                queue.CompleteAdding();
                try { client.Close(); } catch { /* closed */ }
            }
        }
    }
}
