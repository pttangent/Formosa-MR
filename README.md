# Formosa-MR

Open-source mixed-reality hand rehabilitation research app for Meta Quest 3,
built with Unity 6.3 LTS, URP, Meta XR SDK and OpenXR. Pure hand tracking —
no controllers.

> Research software, not a medical device. It does not diagnose or treat
> any condition.

## What's inside

- **MR Rehabilitation Scene** — the launch scene on the headset: tabletop
  hand-tracking tasks (reach, pinch, grab, placement) with adaptive
  difficulty, movement-quality scoring and a simulated-patient mode for
  development without a headset.
- **MR Control Web** — a therapist control page served by the headset itself
  over LAN (HTTP + WebSocket, QR pairing), so a therapist can place targets,
  switch levels and watch session state from any browser on the same Wi-Fi.
  An optional Cloudflare Workers relay (`relay/`) covers headsets that are
  not on the same network.
- **InputSimulation** — synthetic hand-skeleton data so flex / pinch / grab /
  tracking-loss logic can be tested headlessly.
- **Reproducible project setup** — scenes and prefabs are generated from C#
  editor code (`Assets/Editor/`), never hand-edited YAML, so every change is
  reviewable in git. See `AGENTS.md` for the ground rules.

## Requirements

- Unity 6000.3.30f1 (Unity 6.3 LTS) with Android Build Support, OpenJDK 17,
  NDK r27c, SDK 34–37
- Meta Quest 3 (arm64, minSdk 32, targetSdk 36)
- Packages are pinned in `Packages/manifest.json` (Meta XR SDK 210.0.0,
  OpenXR 1.18.1, URP 17.3.0)

## Commands

Run from the repo root:

| Task | Command |
|---|---|
| Rebuild scene(s) | `scripts/scene.sh` |
| Validate scenes / compile | `scripts/validate.sh` |
| EditMode tests | `scripts/test.sh` |
| PlayMode tests | `scripts/test.sh PlayMode` |
| Build Quest APK | `scripts/build.sh` → `Builds/formosa-vr.apk` |
| Install + launch on Quest | `scripts/deploy.sh` (needs `adb devices`) |

## Docs

- `docs/mr-control-protocol.md` — headset ↔ MR Control Web protocol
- `docs/therapist-placement.md` — spatial placement model
- `docs/adaptive-bubble-lab.md` — adaptive difficulty lab
- `docs/formosa-design-language.md` — visual design language

## License

MIT — see `LICENSE`. Third-party packages (Meta XR SDK, TextMesh Pro, etc.)
remain under their own licenses.

---

## 中文摘要

Formosa-MR 是 Quest 3 純手部追蹤的 MR 手部復健研究應用（Unity 6.3 LTS）。
頭顯端是 MR Rehabilitation Scene（桌面手部任務、自適應難度、動作品質評分），
治療師端是頭顯自己 serve 的 MR Control Web（區網瀏覽器開、QR 配對）。
場景全部由 C# 程式生成、可在 git 裡 review。研究軟體，非醫療器材。
