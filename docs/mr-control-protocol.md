# MR Rehabilitation Scene ↔ MR Control Web

Two roles, no "client" naming:

| Role | Runs on | Code |
|---|---|---|
| **MR Rehabilitation Scene** — hosts the session | Quest 3 (`Assets/Scenes/MRRehabilitation.unity`) | `Assets/Scripts/Rehabilitation/`, `Assets/Scripts/RemoteControl/` |
| **MR Control Web** — therapist controller | any phone / tablet / laptop browser on the same Wi-Fi | `Assets/Resources/ControlWeb/index.html` (served by the headset) |

## Pairing (same idea as the Collector「教學機」link)

1. The scene starts a LAN server on port **8787** and shows a QR + 6-digit code in front of the patient:
   `http://<quest-wifi-ip>:8787/?k=<code>`.
2. The therapist scans the QR with the phone camera → the browser opens the page with the code →
   the page sends `pair` → it becomes the **controller**. Typing the 6 digits at `http://<ip>:8787` does the same.
3. One controller at a time. Pairing from another device takes control; the old one drops to read-only viewer.
4. 5 wrong codes lock pairing for 30 s. Unpaired connections receive no state or subject data.
5. The page remembers the code and reconnects by itself. If the controller disconnects mid-task, the task pauses.

On the same Wi-Fi no internet is needed. From anywhere else the **cloud relay** is used (next section).

## Cloud relay (outside the headset's Wi-Fi)

`relay/` is a Cloudflare Worker with one Durable Object per room, deployed with `scripts/relay-deploy.sh` to
`https://formosa-mr-relay.formosa-signaling-cloudflare.workers.dev` (`RelayConfig.BaseUrl`).

- At start the headset makes a random room id + secret and dials out to `wss://…/ws/<room>?role=host&secret=…`.
  The QR then encodes `https://…/?r=<room>&k=<code>`; the LAN address is still printed under it.
- The relay serves the same MR Control Web page and only forwards frames; the 6-digit pairing, the single-controller
  rule and every command check still run on the headset. Relayed connections get ids ≥ 2^20 (`CloudRelay.IdBase`).
- Frames: therapist → headset `{"c":id,"t":"open|msg|close","d":"…"}`; headset → therapist `{"c":id,"d":"…"}` or
  binary `[uint32 id][JPEG]`, so preview frames reach only that (paired) therapist.
- Session-record download (`/sessions`) is LAN-only; over the relay the page says so.
- Rooms expire 7 days after the last headset connect. `relay/test/relay.test.mjs` tests a running relay
  (`RELAY=<url> node --test test/relay.test.mjs`). `scripts/scene.sh RelaySmoke.Run` runs the real session logic
  headless against the relay for driving the page without a headset.

## Transport

HTTP `GET /` (page), WebSocket `/ws` (JSON text frames, binary frames = JPEG preview),
`GET /sessions?k=CODE` (list), `GET /sessions/<file>.jsonl?k=CODE` (download a session record).

## Messages

Web → scene: `{"id":"c1","type":"…", …}`; every command except `pair` / `ping` gets
`{"type":"ack","id":"c1","command":"…","ok":true|false,"error":"…"}`.

| type | fields | notes |
|---|---|---|
| `pair` | `code` | reply is `hello` with `role` = controller / viewer / unpaired, `reason` = bad_code / locked / taken_over |
| `ping` | `t` (ms) | echoed as `state.pong` for latency |
| `subject.set` | `subject{subjectId, sex, age, handedness, affectedSide, notes}` | starts a new session record; not while a task runs |
| `calibration.start` | `mode` = auto / both_hands / one_hand / manual | auto: MRUK scene TABLE (Space Setup) → else 2.5 s of depth raycasts; failure leaves `calibrationError` |
| `calibration.adjust` | `dx dy dz` (m, table frame), `yaw` (deg) | clamped ±0.2 m / ±45° |
| `calibration.confirm` / `calibration.cancel` | | |
| `scene.reset` | | removes objects, stops task |
| `object.spawn` | `kind` = cube / sphere / cylinder, `x z` (m, table-local) | max 20 objects, needs a table |
| `object.remove` | `objectId` | |
| `object.move` | `objectId`, `x z` (table-local m) | therapist drags an object on the web map |
| `object.highlight` | `target` = object / target / "" , `objectId`, `seconds` | pulsing ring under the object or the current target |
| `targets.set` | `points[{x,z}]`, `order` = sequence / random | therapist-placed touch targets; empty = random |
| `reach.measure` | `hand` | 8 s; max reach per direction (9 sectors, −90°…+90°) from the seated point |
| `trunk.settings` | `trunk{threshold, cue, strict}` | head displacement from the seated baseline = trunk compensation; strict = leaning touches don't count |
| `trunk.baseline` | | current posture as the seated baseline (also set at every task start) |
| `layout.save` / `layout.load` / `layout.delete` | `name` | arrangements (objects + targets) in table-local coordinates, stored on the headset |
| `physics.update` | `physics{gravityScale, mass, friction, bounciness, damping, objectScale, targetRadius}` | clamped; ack carries applied values |
| `interaction.update` | `grab{allowPinch, allowGrip, pinchThreshold, gripThreshold, releaseRatio, grabRadius, assist}` | clamped; ack carries applied values; assist = 60 % thresholds, 2× reach |
| `instruction.show` | `text` (≤120), `seconds` (0 = until cleared) | |
| `instruction.clear` | | |
| `task.start` | `taskKind` = touch / bubbles | needs subject (id, sex, age) + confirmed calibration |
| `task.pause` / `task.resume` / `task.stop` | | |
| `bubble.settings` | `bubble{layout, grid, policy, reward, learning, epsilon, diameter, lifetime, count, hand, width, height, depth, near, baseHeight}` | not while a set runs; changing layout/grid resets the maps; ack carries applied values |
| `bubble.cells` | `cells[]` forbidden cell indices | index = (z·ny + y)·nx + x |
| `bubble.next` | `cell` | therapist picks the next bubble (no learning on that step) |
| `bubble.reset_q` | | clears this subject's Q-table for the current layout/grid/mode |
| `view.set` | `source` = off / headset / virtual | headset: MediaProjection of the composited view (passthrough + virtual), 1280×720 JPEG @10 fps, needs a one-time consent tap in the headset; virtual: 640×360 @5 fps preview camera |

Scene → web `state` (5 Hz, paired connections only): role, subject, calibration stage/progress/quality,
table pose/size/source, task/time/touches, grab params + grab counts + held object per hand, view + viewStatus, `targets`, `targetOrder`, `targetIndex`, `highlight`, `reach` (origin + sectors), `trunk` (offset, over, events), `layouts`, `taskKind`, `bubble` (settings, grid dims, forbidden/cooling cells, per-cell shows/pops/meanK/qmax, current cell, last result/K/reward, ε), hand tracking L/R, fps, battery, instruction, physics, objects (table-local).

## Session record

`<persistentDataPath>/sessions/<yyyyMMdd-HHmmss>_<subjectId>.jsonl` on the headset — first line the subject,
then timestamped `calibration`, `task.start/pause/resume/stop` (touches, seconds), `physics`, `instruction`,
`scene.reset`, `controller`, `grab` / `release` (hand, object, pinch|grip), `grab.params`, `bubble` (cell, x/y/z, result, K, m1–m4, seconds, path, peak speed, reward, policy), `bubble.settings`, `bubble.cells` events. Q-tables per subject: `<persistentDataPath>/qtables/<subject>_<layout>_<grid>_<mode>.json`. Nothing is written before a subject is entered. Raw hand skeleton data is not stored or streamed.

## Not done yet

- Streaming is JPEG over the LAN WebSocket (not WebRTC/H.264); fine for monitoring, not for recording quality.
- Pick-and-place task scoring, voice prompts.
- Off-LAN control through the formosa-research signaling worker.
