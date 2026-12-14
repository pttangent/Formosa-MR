// MR Control relay (Cloudflare Worker + one Durable Object per room).
//
//  - The headset (MR Rehabilitation Scene) dials OUT to  wss://<worker>/ws/<room>?role=host&secret=<s>
//    The first host to use a room claims it with its secret; later hosts need the same secret.
//  - Therapist pages load https://<worker>/?r=<room>&k=<code> and connect to  wss://<worker>/ws/<room>?role=controller
//  - The relay never interprets the control protocol: pairing (6-digit code), the single-controller rule and every
//    command check still happen on the headset. It only forwards:
//      controller text  -> host as {"c":<connId>,"t":"open"|"msg"|"close","d":"<text>"}
//      host text        -> controller <c> from {"c":<connId>,"d":"<text>"}
//      host binary      -> controller <c> from [4-byte big-endian connId][JPEG bytes]
//  - Nothing is stored except the room secret and a connection counter; rooms expire 7 days after the last host connect.
import page from "../public/index.html";
// same page as the headset serves, marked so it runs in cloud mode (makes a room and shows its QR)
const cloudPage = page.replace('<meta name="formosa-mode" content="lan">', '<meta name="formosa-mode" content="relay">');

const ROOM_RE = /^[A-Za-z0-9]{10,32}$/;

export default {
  async fetch(request, env) {
    const url = new URL(request.url);
    if (url.pathname === "/" || url.pathname === "/index.html") {
      return new Response(cloudPage, { headers: { "content-type": "text/html; charset=utf-8", "cache-control": "no-store" } });
    }
    const m = /^\/ws\/([^/]+)$/.exec(url.pathname);
    if (m) {
      if (!ROOM_RE.test(m[1])) return new Response("bad room", { status: 400 });
      if (request.headers.get("Upgrade") !== "websocket") return new Response("expected websocket", { status: 426 });
      const stub = env.ROOMS.get(env.ROOMS.idFromName(m[1]));
      return stub.fetch(request);
    }
    return new Response("not found", { status: 404 });
  },
};

const WEEK = 7 * 24 * 3600 * 1000;

export class Room {
  constructor(state) { this.state = state; }

  async fetch(request) {
    const url = new URL(request.url);
    const role = url.searchParams.get("role");
    const [client, server] = Object.values(new WebSocketPair());

    if (role === "host") {
      const secret = url.searchParams.get("secret") || "";
      if (secret.length < 16) return new Response("bad secret", { status: 403 });
      const stored = await this.state.storage.get("secret");
      if (stored && stored !== secret) {
        // Tell waiting therapist pages, so they can make a fresh room and QR instead of waiting forever.
        for (const c of this.state.getWebSockets("c")) { try { c.send(JSON.stringify({ type: "relay", host: false, refused: true })); } catch {} }
        return new Response("room taken", { status: 403 });
      }
      if (!stored) await this.state.storage.put("secret", secret);
      await this.state.storage.setAlarm(Date.now() + WEEK);
      for (const old of this.state.getWebSockets("host")) { try { old.close(4000, "replaced"); } catch {} }
      this.state.acceptWebSocket(server, ["host"]);
      server.serializeAttachment({ role: "host" });
      // tell the new host about therapists already waiting, and them that the headset is back
      for (const c of this.state.getWebSockets("c")) {
        const a = c.deserializeAttachment();
        server.send(JSON.stringify({ c: a.id, t: "open" }));
        try { c.send(JSON.stringify({ type: "relay", host: true })); } catch {}
      }
    } else if (role === "controller") {
      const id = ((await this.state.storage.get("next")) || 1);
      await this.state.storage.put("next", id + 1 > 0x7fffffff ? 1 : id + 1);
      this.state.acceptWebSocket(server, ["c", "c" + id]);
      server.serializeAttachment({ role: "c", id });
      const host = this.host();
      server.send(JSON.stringify({ type: "relay", host: !!host }));
      if (host) host.send(JSON.stringify({ c: id, t: "open" }));
    } else {
      return new Response("bad role", { status: 400 });
    }
    return new Response(null, { status: 101, webSocket: client });
  }

  host(except) {
    // a socket that is closing can still be listed; only an open, different socket counts
    return this.state.getWebSockets("host").find(s => s !== except && s.readyState === 1) || null;
  }

  webSocketMessage(ws, msg) {
    const a = ws.deserializeAttachment();
    if (a.role === "host") {
      if (typeof msg === "string") {
        let e; try { e = JSON.parse(msg); } catch { return; }
        if (typeof e.c !== "number" || typeof e.d !== "string") return;
        for (const s of this.state.getWebSockets("c" + e.c)) s.send(e.d);
      } else {
        if (msg.byteLength < 5) return;
        const id = new DataView(msg).getUint32(0);
        const body = msg.slice(4);
        for (const s of this.state.getWebSockets("c" + id)) s.send(body);
      }
      return;
    }
    if (typeof msg !== "string") return;   // therapists only send JSON commands
    const host = this.host();
    if (host) host.send(JSON.stringify({ c: a.id, t: "msg", d: msg }));
    else ws.send(JSON.stringify({ type: "relay", host: false }));
  }

  webSocketClose(ws) { this.gone(ws); }
  webSocketError(ws) { this.gone(ws); }

  gone(ws) {
    const a = ws.deserializeAttachment();
    if (!a) return;
    if (a.role === "host") {
      if (this.host(ws)) return;   // replaced by a newer host connection
      for (const c of this.state.getWebSockets("c")) { try { c.send(JSON.stringify({ type: "relay", host: false })); } catch {} }
    } else {
      const host = this.host(ws);
      if (host) { try { host.send(JSON.stringify({ c: a.id, t: "close" })); } catch {} }
    }
  }

  async alarm() { await this.state.storage.deleteAll(); }
}
