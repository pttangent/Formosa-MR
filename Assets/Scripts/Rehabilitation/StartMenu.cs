using System;
using System.Collections.Generic;
using Formosa.MR.HandTracking;
using Formosa.MR.RemoteControl;
using UnityEngine;
using UnityEngine.UI;

namespace Formosa.MR.Rehabilitation
{
    /// <summary>Fingertip "poke" on a flat panel: press when the tip crosses the surface from the front inside a button.</summary>
    public sealed class PokeDetector
    {
        public float hoverDepth = 0.06f;   // m in front of the panel where a button lights up
        public float pressDepth = 0.008f;  // m in front of the panel that counts as touching
        public float cooldown = 0.6f;
        readonly float[] lastZ = { float.NaN, float.NaN };
        float readyAt;

        /// <summary>
        /// tips: fingertips in panel-local metres (x right, y up, z = distance in FRONT of the panel, positive toward the
        /// user). Returns the pressed button index or −1; <paramref name="hover"/> = button under a near fingertip.
        /// </summary>
        public int Update(float now, Vector3?[] tips, IList<Rect> buttons, out int hover)
        {
            hover = -1;
            int pressed = -1;
            for (int h = 0; h < tips.Length && h < 2; h++)
            {
                if (!tips[h].HasValue) { lastZ[h] = float.NaN; continue; }
                var t = tips[h].Value;
                int over = -1;
                for (int i = 0; i < buttons.Count; i++) if (buttons[i].Contains(new Vector2(t.x, t.y))) { over = i; break; }
                if (over >= 0 && t.z < hoverDepth && t.z > -0.05f) hover = over;
                bool crossed = !float.IsNaN(lastZ[h]) && lastZ[h] > pressDepth && t.z <= pressDepth && t.z > -0.05f;
                if (crossed && over >= 0 && now >= readyAt) { pressed = over; readyAt = now + cooldown; }
                lastZ[h] = t.z;
            }
            return pressed;
        }
    }

    /// <summary>
    /// First thing the patient (or developer) sees in the headset, operated by touching buttons with a fingertip:
    ///   直接開始    — standalone: calibrate and run tasks from in-headset buttons (debugging without a therapist)
    ///   連結治療師  — the passthrough camera scans the QR on the therapist's page, then the page takes control
    /// The menu hides while a therapist is connected and returns if the therapist leaves.
    /// </summary>
    public sealed class StartMenu : MonoBehaviour
    {
        [Serializable]
        public class Button
        {
            public string action; public RectTransform rect; public Image image; public Text label;
            public RectTransform lip; public bool primary;
            [NonSerialized] public Vector2 rest; [NonSerialized] public bool hasRest;
        }

        public Transform head;
        public RehabSceneController scene;
        public SessionHost host;
        public GameObject mainPanel, localPanel, connectPanel;
        public Text localStatus, connectStatus, localPauseLabel;
        public List<Button> buttons = new List<Button>();
        public float distance = 0.42f;
        public float dockScale = 0.0007f, freeScale = 0.001f;
        // Formosa Companion: orange #FD8D33 → hover #FEAA66; secondary cream #FEF8F4 → hover #FFE3CC
        public Color idle = new Color32(0xFD, 0x8D, 0x33, 0xFF), hot = new Color32(0xFE, 0xAA, 0x66, 0xFF);
        public Color idle2 = new Color32(0xFE, 0xF8, 0xF4, 0xFF), hot2 = new Color32(0xFF, 0xE3, 0xCC, 0xFF);
        float pressedUntil; Button pressedButton;

        public string Mode { get; private set; } = "main";   // main | local | connect | hidden
        readonly PokeDetector poke = new PokeDetector();
        Pose anchor;

        void Start() { Show("main"); SnapToHead(); }

        public void Show(string mode)
        {
            Mode = mode;
            if (mainPanel) mainPanel.SetActive(mode == "main");
            if (localPanel) localPanel.SetActive(mode == "local");
            if (connectPanel) connectPanel.SetActive(mode == "connect");
            SnapToHead();
        }

        void Update()
        {
            bool therapist = host && host.Session != null && host.Session.Controller >= 0;
            if (therapist && Mode != "hidden") { Show("hidden"); return; }
            if (!therapist && Mode == "hidden") Show(host && host.Connecting ? "connect" : "main");
            if (Mode == "hidden") return;

            if (!Dock()) Follow();
            RefreshText();
            var hands = scene ? scene.Hands : null;
            var tips = new Vector3?[2];
            if (hands != null)
                for (int i = 0; i < 2; i++)
                    if (hands.TryGetHand((Side)i, out var h)) tips[i] = ToPanel(h.indexTip);
            var rects = new List<Rect>(); var visible = new List<Button>();
            foreach (var b in buttons)
                if (b.rect && b.rect.gameObject.activeInHierarchy) { rects.Add(PanelRect(b.rect)); visible.Add(b); }
            int pressed = poke.Update(Time.time, tips, rects, out int hover);
            for (int i = 0; i < visible.Count; i++)
            {
                var b = visible[i];
                if (b.image) b.image.color = b.primary ? (i == hover ? hot : idle) : (i == hover ? hot2 : idle2);
                if (!b.hasRest) { b.rest = b.rect.anchoredPosition; b.hasRest = true; }
                // the face sinks onto its lip while pressed (Companion press: down by half the lip)
                bool down = b == pressedButton && Time.time < pressedUntil;
                b.rect.anchoredPosition = b.rest + (down ? new Vector2(0, -4) : Vector2.zero);
            }
            if (pressed >= 0)
            {
                pressedButton = visible[pressed]; pressedUntil = Time.time + 0.15f;
                Formosa.MR.Labs.Fx.Click(pressedButton.rect.position);
                Do(pressedButton.action);
            }
        }

        /// <summary>World point → panel-local metres with z positive in front of the panel (toward the user).</summary>
        Vector3 ToPanel(Vector3 world)
        {
            var l = transform.InverseTransformPoint(world);   // canvas units (mm) — z positive = behind the panel
            var s = transform.lossyScale.x;
            return new Vector3(l.x * s, l.y * s, -l.z * s);
        }

        Rect PanelRect(RectTransform r)
        {
            var corners = new Vector3[4]; r.GetWorldCorners(corners);
            var a = ToPanel(corners[0]); var c = ToPanel(corners[2]);
            return Rect.MinMaxRect(Mathf.Min(a.x, c.x), Mathf.Min(a.y, c.y), Mathf.Max(a.x, c.x), Mathf.Max(a.y, c.y));
        }

        /// <summary>Button actions (also used by tests).</summary>
        public void Do(string action)
        {
            switch (action)
            {
                case "local": host.StartLocal(); Show("local"); break;
                case "connect": host.BeginTherapistScan(); Show("connect"); break;
                case "cancel": host.CancelTherapistScan(); Show("main"); break;
                case "rescan": host.BeginTherapistScan(); break;
                case "menu": scene.StopTask(); Show("main"); break;
                case "task:physics": case "task:mechanical": case "task:assembly": case "task:tabletop": case "task:bubbles":
                    if (scene.TaskState != "idle") scene.StopTask();
                    scene.ConfigureLab(12, "right", "");
                    if (!scene.StartTask(action.Substring(5), out var err)) scene.ShowInstruction(err == "calibration_required" ? "請先找到桌面（自動找桌面或手掌校準）" : "無法開始：" + err, 4);
                    break;
                case "cal_auto": scene.StartCalibration("auto"); break;
                case "cal_hands": scene.StartCalibration("both_hands"); break;
                case "cal_ok": scene.ConfirmCalibration(out _); break;
                case "touch": scene.StartTask("touch", out _); break;
                case "bubbles": scene.StartTask("bubbles", out _); break;
                case "pause": if (scene.TaskState == "running") scene.PauseTask(); else scene.ResumeTask(); break;
                case "stop": scene.StopTask(); break;
            }
        }

        void RefreshText()
        {
            if (Mode == "local" && localStatus && scene)
            {
                var st = new StateMessage(); scene.FillState(st);
                string cal = st.calibration == "done" ? "桌面已校準" : st.calibration == "review" ? "請按「確認桌面」" : st.calibration == "detecting" ? "尋找桌面中…" :
                             st.calibration == "waiting_for_hands" || st.calibration == "sampling" ? "雙手平放桌面…" : string.IsNullOrEmpty(st.calibrationError) ? "尚未校準" : "找不到桌面，請用手掌校準";
                string task = st.task == "idle" ? "選一個關卡開始" : (st.task == "paused" ? "暫停中" : "進行中") +
                    (st.taskKind == "bubbles" ? $"　泡泡 {st.bubble.popped}/{st.bubble.done}" : !string.IsNullOrEmpty(st.lab.kind) && st.taskKind == st.lab.kind ? $"　{st.lab.title} {st.lab.successes}/{st.lab.goal}" : $"　碰觸 {st.touches}");
                localStatus.text = $"{cal}　｜　{task}";
                if (localPauseLabel) localPauseLabel.text = st.task == "paused" ? "繼續" : "暫停";
            }
            if (Mode == "connect" && connectStatus && host) connectStatus.text = host.ConnectMessage;
        }

        /// <summary>
        /// While training standalone on a calibrated table the menu lies at the table's left edge, tilted up toward the
        /// eyes — reachable, out of the work area and out of the line of sight to it.
        /// </summary>
        bool Dock()
        {
            bool onTable = Mode == "local" && scene && scene.tableVisual && scene.tableVisual.activeInHierarchy && head;
            transform.localScale = Vector3.one * (onTable ? dockScale : freeScale);
            if (!onTable) return false;
            var t = scene.tableAnchor;
            var vs = scene.tableVisual.transform.localScale;
            float halfW = vs.x * RehabSceneController.DefaultTableSize.x * 0.5f, halfD = vs.z * RehabSceneController.DefaultTableSize.y * 0.5f;
            var p = t.TransformPoint(new Vector3(-halfW - 0.06f, 0.1f, -halfD + 0.16f));
            var face = p - head.position; face.y *= 0.6f;     // tilt up toward the eyes, not fully
            var rot = Quaternion.LookRotation(face.sqrMagnitude > 1e-6f ? face : t.forward, Vector3.up);
            transform.position = Vector3.Lerp(transform.position, p, Time.deltaTime * 4f);
            transform.rotation = Quaternion.Slerp(transform.rotation, rot, Time.deltaTime * 4f);
            return true;
        }

        void Follow()
        {
            if (!head) return;
            var f = Flat(head.forward);
            if (Vector3.Angle(f, Flat(transform.position - head.position)) > 40f) SnapToHead();
            transform.position = Vector3.Lerp(transform.position, anchor.position, Time.deltaTime * 3f);
            transform.rotation = Quaternion.Slerp(transform.rotation, anchor.rotation, Time.deltaTime * 3f);
        }

        void SnapToHead()
        {
            if (!head) return;
            var f = Flat(head.forward);
            anchor = new Pose(head.position + f * distance + Vector3.down * 0.12f, Quaternion.LookRotation(f));
            transform.SetPositionAndRotation(anchor.position, anchor.rotation);
        }

        static Vector3 Flat(Vector3 v) { v.y = 0; return v.sqrMagnitude < 1e-6f ? Vector3.forward : v.normalized; }
    }
}
