# formosa-vr — agent guide

Quest 3 hand-tracking rehabilitation app. Unity 6.3 LTS (see `ProjectSettings/ProjectVersion.txt`), URP, Meta XR SDK, Android/IL2CPP/ARM64.

## Ground rules
- Change the project through **code + headless Unity**, never by hand-editing `.unity` / `.prefab` / `.asset` YAML.
- Scene/prefab/component setup lives in C# under `Assets/Editor/` (static methods run with `-executeMethod`), so every change is reproducible and reviewable in git.
- Headless Unity cannot run while the same project is open in the Editor GUI (project lock). If the Editor is open, drive it with `unity command` / `unity command script eval` instead (Pipeline package is installed).
- After every change: `scripts/validate.sh` and `scripts/test.sh` must pass. Read `Logs/ci/*.log` on failure (search for `error CS` / `Exception`).

## Commands (run from repo root)
| Task | Command |
|---|---|
| Rebuild scene(s) | `scripts/scene.sh` (or `scripts/scene.sh Class.Method`) |
| Validate scenes / compile | `scripts/validate.sh` |
| EditMode tests | `scripts/test.sh` → `Logs/ci/results-EditMode.xml` |
| PlayMode tests | `scripts/test.sh PlayMode` |
| Build Quest APK | `scripts/build.sh` → `Builds/formosa-vr.apk` |
| Install + launch on Quest | `scripts/deploy.sh` (needs `adb devices`) |
| Deploy cloud relay | `scripts/relay-deploy.sh` (needs `wrangler login`) |
| Live Editor control | `unity status`, `unity command`, `unity command script eval '<C#>'` |

## Layout
- `Assets/Editor/` — SceneBuilder, SceneValidator, BuildQuest (batch-mode entry points)
- `Assets/Scripts/HandTracking|HandPhysics|Rehabilitation|InputSimulation/`
- `Assets/Scripts/InputSimulation/` — synthetic hand-skeleton data so tests can exercise flex/pinch/grab/tracking-loss without a headset
- `Assets/Scripts/RemoteControl/` — session host on the headset: LAN HTTP+WebSocket server, QR pairing, protocol, session log
- `Assets/Resources/ControlWeb/index.html` — **MR Control Web** (therapist page, served by the headset)
- `Assets/Scenes/MRRehabilitation.unity` — **MR Rehabilitation Scene** (launch scene), built by `RehabSceneBuilder`; `XRProjectSetup` sets OpenXR/Meta features
- Naming: say "MR Rehabilitation Scene" (host) and "MR Control Web" (controller) — never "client". Protocol: `docs/mr-control-protocol.md`
- `Assets/Tests/EditMode|PlayMode/`

## Verification ladder
1. Headless logic tests (this repo's scripts) 2. Meta XR Simulator (visual/interaction, needs GPU + Editor) 3. Quest 3 device via `scripts/deploy.sh`.
