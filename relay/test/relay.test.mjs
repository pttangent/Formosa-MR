// Integration test against a running relay (wrangler dev or the deployed worker):
//   RELAY=http://127.0.0.1:8799 node --test test/
import test from "node:test";
import assert from "node:assert/strict";

const BASE = process.env.RELAY || "http://127.0.0.1:8799";
const WS = BASE.replace(/^http/, "ws");
const room = "test" + Math.random().toString(36).slice(2, 12).padEnd(10, "x");
const secret = "s".repeat(8) + Math.random().toString(36).slice(2);

function open(url) {
  return new Promise((resolve, reject) => {
    const ws = new WebSocket(url); ws.binaryType = "arraybuffer";
    const inbox = []; let waiter = null;
    ws.onmessage = e => { inbox.push(e.data); if (waiter) { const w = waiter; waiter = null; w(); } };
    ws.next = async (ms = 3000) => {
      if (!inbox.length) await new Promise((res, rej) => { waiter = res; setTimeout(() => rej(new Error("timeout")), ms); });
      return inbox.shift();
    };
    ws.onopen = () => resolve(ws); ws.onerror = reject;
  });
}

test("page is served", async () => {
  const r = await fetch(BASE + "/");
  assert.equal(r.status, 200);
  assert.match(await r.text(), /MR Control Web/);
});

test("controller <-> host relaying, binary targeting, room secret", async () => {
  const ctl = await open(`${WS}/ws/${room}?role=controller`);
  assert.deepEqual(JSON.parse(await ctl.next()), { type: "relay", host: false });

  const host = await open(`${WS}/ws/${room}?role=host&secret=${secret}`);
  const opened = JSON.parse(await host.next());
  assert.equal(opened.t, "open");
  assert.deepEqual(JSON.parse(await ctl.next()), { type: "relay", host: true });

  ctl.send(JSON.stringify({ type: "pair", code: "123456" }));
  const fwd = JSON.parse(await host.next());
  assert.equal(fwd.t, "msg"); assert.equal(fwd.c, opened.c);
  assert.equal(JSON.parse(fwd.d).code, "123456");

  host.send(JSON.stringify({ c: opened.c, d: JSON.stringify({ type: "hello", role: "controller" }) }));
  assert.equal(JSON.parse(await ctl.next()).role, "controller");

  const frame = new Uint8Array(9); new DataView(frame.buffer).setUint32(0, opened.c); frame.set([0xff, 0xd8, 1, 2, 3], 4);
  host.send(frame.buffer);
  const got = new Uint8Array(await ctl.next());
  assert.deepEqual([...got], [0xff, 0xd8, 1, 2, 3]);

  // a second controller does not receive the first one's frames
  const other = await open(`${WS}/ws/${room}?role=controller`);
  await other.next();   // relay host:true
  const open2 = JSON.parse(await host.next());
  assert.notEqual(open2.c, opened.c);
  host.send(frame.buffer);
  await assert.rejects(other.next(500));

  // wrong secret cannot take the room
  await assert.rejects(open(`${WS}/ws/${room}?role=host&secret=${"x".repeat(20)}`));

  ctl.close();
  const closed = JSON.parse(await host.next());
  assert.equal(closed.t, "close"); assert.equal(closed.c, opened.c);
  host.close();
  assert.deepEqual(JSON.parse(await other.next()), { type: "relay", host: false });
  other.close();
});

test("bad room ids are rejected", async () => {
  assert.equal((await fetch(`${BASE}/ws/bad!room`)).status, 400);
  assert.equal((await fetch(`${BASE}/ws/shortroom`)).status, 400);
});
