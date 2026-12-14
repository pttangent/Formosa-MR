# MR Rehabilitation Scene ↔ MR Control Web

Two roles, no "client" naming:

| Role | Runs on | Code |
|---|---|---|
| **MR Rehabilitation Scene** — hosts the session | Quest 3 (`Assets/Scenes/MRRehabilitation.unity`) | `Assets/Scripts/Rehabilitation/`, `Assets/Scripts/RemoteControl/` |
| **MR Control Web** — therapist controller | any phone / tablet / laptop browser on the same Wi-Fi | `Assets/Resources/ControlWeb/index.html` (served by the headset) |

## Pairing (same idea as the Collector「教學機」link)

The headset opens on a start menu (fingertip buttons, `StartMenu`):

- **直接開始** — standalone: in-headset buttons for table calibration and the touch / bubble tasks. No therapist,
  no network; for debugging and self-practice.
- **連結治療師** — the Quest 3 passthrough camera (`HeadsetQrScanner` → Java `QrScanner` + ZXing; needs
  `horizonos.permission.HEADSET_CAMERA`, Horizon OS v74+) scans the QR shown on the therapist's page:
  1. The therapist opens the page — `https://mrrelay.aifree.win` from anywhere, or `http://<quest-ip>:8787` on the
     same Wi-Fi (the IP is logged at start). The page makes a 6-digit code (and, on the relay, a random room) and
     shows them as a QR: `…/?r=<room>&k=<code>` (relay) or `…/?k=<code>` (LAN).
  2. Relay QR: the headset joins room `r` as host with its own secret and takes `k` as its pairing code; the page
     then sends `pair` with `k`. LAN QR: the page has already sent `offer` with `k` (not a pairing attempt — nothing
     is counted); when the headset scans `k` that connection becomes the controller.
- One controller at a time. Pairing from another device takes control; the old one drops to read-only viewer.
- 5 wrong `pair` codes lock pairing for 30 s. Unpaired connections receive no state or subject data.
- The page keeps `r`/`k` in its address, so a reload reconnects. If the controller disconnects mid-task, the task
  pauses and the headset shows its start menu again.

On the same Wi-Fi no internet is needed. From anywhere else the **cloud relay** is used (next section).

## Cloud relay (outside the headset's Wi-Fi)

`relay/` is a Cloudflare Worker with one Durable Object per room, deployed with `scripts/relay-deploy.sh` to
`https://mrrelay.aifree.win` (custom domain; also `formosa-mr-relay.formosa-signaling-cloudflare.workers.dev`).

- The page served by the relay is the headset's page with `formosa-mode` set to `relay`; it picks the room.
- After scanning, the headset dials out to `wss://…/ws/<room>?role=host&secret=…` (first host claims the room).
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
| `task.start` | `taskKind` = touch / bubbles / a level | needs confirmed calibration only; subject info is optional |
| `task.pause` / `task.resume` / `task.stop` | | |
| `bubble.settings` | `bubble{layout, grid, policy, reward, learning, epsilon, diameter, lifetime, count, hand, width, height, depth, centerX, midlineOffset, near, baseHeight}` | not while a set runs; changing layout/grid resets the maps; ack carries applied values |
| `bubble.cells` | `cells[]` forbidden cell indices | index = (z·ny + y)·nx + x |
| `bubble.next` | `cell` | therapist picks the next bubble (no learning on that step) |
| `bubble.reset_q` | | clears this subject's Q-table for the current layout/grid/mode |
| `view.set` | `source` = off / headset / virtual | headset: MediaProjection of the composited view (passthrough + virtual), 1280×720 JPEG @10 fps, needs a one-time consent tap in the headset; virtual: 640×360 @5 fps preview camera |

Scene → web `state` (5 Hz, paired connections only): role, subject, calibration stage/progress/quality,
table pose/size/source, task/time/touches, grab params + grab counts + held object per hand, view + viewStatus, `targets`, `targetOrder`, `targetIndex`, `highlight`, `reach` (origin + sectors), `trunk` (offset, over, events), `layouts`, `taskKind`, `bubble` (settings, grid dims, forbidden/cooling cells, per-cell shows/pops/meanK/qmax, current cell, leftCell/rightCell, leftPops/rightPops, last result/K/reward, ε), hand tracking L/R, fps, battery, instruction, physics, objects (table-local).

## Session record

`<persistentDataPath>/sessions/<yyyyMMdd-HHmmss>_<subjectId>.jsonl` on the headset — first line the subject,
then timestamped `calibration`, `task.start/pause/resume/stop` (touches, seconds), `physics`, `instruction`,
`scene.reset`, `controller`, `grab` / `release` (hand, object, pinch|grip), `grab.params`, `bubble` (hand, cell, x/y/z, result, K, m1–m4, seconds, path, peak speed, reward, policy), `bubble.settings`, `bubble.cells` events. Q-tables per subject: `<persistentDataPath>/qtables/<subject>_<layout>_<grid>_<mode>.json`. Nothing is written before a subject is entered. Raw hand skeleton data is not stored or streamed.

## Not done yet

- Streaming is JPEG over the LAN WebSocket (not WebRTC/H.264); fine for monitoring, not for recording quality.
- Pick-and-place task scoring, voice prompts.
- Off-LAN control through the formosa-research signaling worker.


## Levels (task.start)

`{"type":"task.start","taskKind":K,"reps":12,"side":"right","mode":""}` — K is one of:

| taskKind | Level (plan) | Trains | mode |
|---|---|---|---|
| `physics` | Hand Physics Lab 推動與搬運 | open-hand push, grasp & carry rigid blocks into the green zone | `""` \| `stack` |
| `mechanical` | Mechanical Lab 按鈕・旋鈕・拉桿 | fingertip press (12 mm travel), pinch + forearm rotation to a mark, pull a lever toward the body | `""` (in turn) \| `button` \| `knob` \| `lever` |
| `assembly` | Assembly Lab 捏取與組裝 | guide the peg into a bore to within 5 mm of its floor, release and let it settle for 200 ms | `""` \| `any` |
| `tabletop` | Tabletop Lab 桌面接觸與滑動 | fingertip contact taps (therapist targets if set) and sliding a puck along the table | `""` \| `tap` \| `slide` |
| `equipment` | 復健器材庫 | one hand-fitted device per set | `ladder` \| `wheel` \| `tower` \| `bike` \| `box` \| `turn` \| `stand` |
| `bubbles` | Adaptive Bubble Lab | see docs/adaptive-bubble-lab.md | — |
| `touch` | Tabletop touch targets with trunk monitoring | palm/fingertip touches | — |

`reps` (1–200, default 12) ends a scripted set; `side` places devices/zones toward the trained side. State carries
`lab {kind,title,step,prompt,successes,misses,goal,seconds,surfaceShift}`. Strict trunk mode makes a compensated
success count as a miss. Layout and feedback rules: docs/spatial-design-guidelines.md; look: docs/formosa-design-language.md.


## Physical insertion

Each peg is a free rigid body. The socket wall and floor are solid. There is no snap, ejection, board refill or automatic end at the suggested repetition count. An accurately aligned drop can fall in under gravity but does not count as hand-guided insertion. Matching mode records a wrong insertion as a miss, leaving that peg in place. Pull it out to try again. Use `task.stop` to finish.

## Equipment

`{"type":"task.start","taskKind":"equipment","mode":"box","reps":12}` starts in `lab.step=fit`. Both hands must be open and tracked for one continuous second. The headset estimates each hand's scale from wrist-to-middle-tip length and index-to-little knuckle span. Grip diameters follow the corresponding hand. The device uses the mean scale, bounded to 75–120%. Sizing stays fixed until the set ends and does not write to the tabletop calibration.

Equipment is a free hand-tracked physics sandbox. Loose parts (climbing bar, rings) are rigid bodies; mechanism parts (crank shaft, wheel, rotator spindles, slider carriages, spring pads) are articulation joints on a fixed frame, so no push, pull or grip can take them off their axle or rail. Nothing snaps, aligns or moves toward a station. A part is taken only by a real grasp: a closed hand (palm on the part, grip at or above `gripThreshold`, at least three fingers curled round it) or, for rings and pegs, thumb and index pads on opposite faces. Bare palms, flat fingers and the assisted-grab setting do not take equipment. The grasp is joined to the part with a joint, so the rendered hand stays on the handle and two hands on one mechanism hold each other back. It releases the moment the hand opens or the pinch parts (release threshold 90% of the grab threshold, no grace time), or, counting a miss and `lab.slips`, when the tracked hand is more than `slip` from the held hand.

On the pairing screen, 換新房間與 QR makes a fresh room and code. A page whose room is held by another host (`{"type":"relay","refused":true}`) does this by itself. The headset derives its host secret from the QR (SHA-256 of room and code), so any rescan of the same QR rejoins.

A count is an observed change that then stays still for `equipment.hold` seconds: the bar resting level on another rung pair, a ring on the other spindle, a full wheel or crank revolution, a slider stroke from one end stop to the other, a rotator turn from one end of `turnArc` to the other, or a spring pad pressed to 80% of `pressDepth`. Counts never drive the mechanism. `reps` is informational for equipment. Send `task.stop` explicitly before remotely starting another device. Standing targets require `supportConfirmed:true` after a therapist confirms physical support. No virtual mechanism provides load-bearing support or physical resistance.

### Equipment difficulty

`task.start` may carry `"equipment":{...}`; omitted fields use the medium preset. Values are clamped on the headset and echoed in `state.lab.equipment`. VR has no force feedback. Each hand is a physics body pulled by the tracked hand with a bounded force; a grasp joins it to the part with a joint, and the rendered hand follows the physics hand. `resistance` sets real joint friction and damping (and damping on loose parts), so a fast tracked hand drags ahead of the held hand. Opening the hand releases at once; a tracked hand more than `slip` from its held hand also lets go (a slip). Background: [equipment-difficulty-research.md](equipment-difficulty-research.md).

| Field | Unit | Range | Easy / Medium / Hard | Applies to |
|---|---|---|---|---|
| `level` | | easy / medium / hard / custom | label only | |
| `resistance` | 0–1 | 0–1 | 0.1 / 0.4 / 0.8 | crank, wheel, rotator, slider, carried bar and rings |
| `slip` | m | 0.05–0.25 | 0.18 / 0.12 / 0.08 | tracked hand to held hand distance that lets go |
| `reach` | m | −0.05–0.20 | 0 / 0 / 0.12 | equipment moved away from the patient, kept on the table |
| `hold` | s | 0–3 | 0 / 0.5 / 1 | ladder, tower, slider, rotator, standing table |
| `rungs` | | 3–8 | 4 / 5 / 7 | ladder |
| `rungSpacing` | m | 0.035–0.12 | 0.08 / 0.065 / 0.045 | ladder |
| `firstRung` | m | 0.05–0.20 | 0.076 | ladder |
| `towerSpan` | m | 0.12–0.40 | 0.16 / 0.20 / 0.34 | ring tower, spindle to spindle |
| `towerRise` | m | 0–0.20 | 0 / 0 / 0.14 | riser under the right spindle |
| `ringHole` | m | 0.03–0.07 | 0.06 / 0.05 / 0.032 | ring bore (spindle 24 mm) |
| `turnArc` | deg | 40–170 | 60 / 90 / 150 | rotator, end to end |
| `wheelRadius` | m | 0.06–0.15 | 0.08 / 0.10 / 0.14 | table wheel handle |
| `boxStroke` | m | 0.08–0.26 | 0.12 / 0.18 / 0.24 | slider travel |
| `pressDepth` | m | 0.003–0.012 | 0.004 / 0.006 / 0.010 | standing-table pads |

In local training, a clap opens the current category with live 3D previews. Selecting another device uses the existing hand scale and table pose. Release the current device before switching. Re-selecting a device reloads it, including any pieces dropped off the table. With a paired therapist, changes remain under MR Control Web control.

## Paired bubble targets

The headset menu offers left, right and both. MR Control Web sends the same values in `bubble.settings.hand`. With `both`, one target per hand starts together and each target accepts only that hand. Left is blue, right orange. Count measures individual bubbles, rounded up to even in paired mode. Completion of one side leaves the other side active until hit or timeout. Pause restores only unfinished targets. The heatmap reports both cells, using −1 for an absent target. Each lane has independent policy history with shared Q values and safety restrictions. A paired set requires a valid cell on each side of the region, clear of the midline by at least the radius plus 8 mm.

`centerX` is the table-local horizontal centre in metres. `near` is the table-local Z position of the near edge. Headset placement clamps these values to the calibrated tabletop with clearance for the current bubble diameter. Remote placement uses explicit therapist coordinates. Moving the region does not detect physical obstacles or remap forbidden indices to world space.

For local paired play, the headset measures the midpoint of opposing palms over a three-second hold after region placement. The table-local X coordinate of the split is `centerX + midlineOffset`. The left and right half-grids stretch independently, leaving the outer edges fixed. Direct therapist starts use the configured split without the headset countdown. Single-hand play has no two-hand prerequisite.


## Spatial placement

`state.items` lists the pieces of the running level in table-local metres: `{id, kind, label, x, z, w, d}` (footprint `w`×`d`). Pieces that are hidden at the moment (for example the puck during a tap trial) are left out. `{"type":"item.move","objectId":N,"x":..,"z":..}` moves a piece; it is kept on the table, keeps its height, and the level goes on using the new place (a moved button still counts presses). Equipment moves as one device, carrying its joints and loose parts. Any hand holding a level piece lets go first.

`object.spawn` accepts `cube`, `sphere`, `cylinder` and `button` (a free push button that clicks at the bottom of its travel). After a calibration is confirmed with nothing on the table, the headset places a free-exploration set (cube, ball, cylinder, button) along the near edge, so the patient can practise while the therapist sets up. The set is removed when a level starts; objects the therapist placed stay and remain graspable during levels.

If the headset is taken off or the app leaves the foreground, a running set pauses. MR Control Web keeps 結束 enabled while the headset is offline and sends `task.stop` as soon as it is back.
