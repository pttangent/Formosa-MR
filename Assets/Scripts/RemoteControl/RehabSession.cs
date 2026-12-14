using System;
using System.Collections.Generic;
using Formosa.MR.AdaptiveBubble;
using Formosa.MR.HandPhysics;
using Formosa.MR.Rehabilitation;
using UnityEngine;

namespace Formosa.MR.RemoteControl
{
    /// <summary>
    /// Session authority for one headset: pairing (QR / 6-digit code), the single controller, subject info and
    /// command dispatch to the scene. Transport-agnostic (connection ids are opaque) so it runs in EditMode tests.
    ///  - A connection that sends the right pairing code becomes the controller; a previous controller drops to viewer.
    ///  - Unpaired connections receive nothing but a hello with role "unpaired".
    ///  - Losing the controller while a task runs pauses the task (safety).
    /// </summary>
    public sealed class RehabSession
    {
        public const int MaxFailedAttempts = 5;
        public const float LockSeconds = 30f;

        readonly IRehabScene scene;
        readonly ISessionLog log;
        readonly Action<int, string> send;
        readonly Dictionary<int, string> roles = new Dictionary<int, string>();   // id -> controller | viewer | unpaired
        readonly Dictionary<int, long> lastPing = new Dictionary<int, long>();
        int failed;
        float lockedUntil;

        public string PairCode { get; private set; }
        public int Controller { get; private set; } = -1;
        public SubjectInfo Subject { get; private set; } = new SubjectInfo();
        public Func<float> Clock = () => Time.realtimeSinceStartup;

        public RehabSession(IRehabScene scene, ISessionLog log, Action<int, string> send, string pairCode = null)
        {
            this.scene = scene; this.log = log; this.send = send;
            PairCode = pairCode ?? NewCode();
        }

        public static string NewCode() => UnityEngine.Random.Range(100000, 1000000).ToString();

        public void RegenerateCode() { PairCode = NewCode(); }

        /// <summary>The headset scanned the therapist page's QR: from now on that page's code is the pairing code.</summary>
        public void SetPairCode(string code)
        {
            if (string.IsNullOrEmpty(code)) return;
            PairCode = code; failed = 0; lockedUntil = 0;
            // a page that is already open and showing this code (LAN) gets control straight away
            foreach (var kv in new List<KeyValuePair<int, string>>(offers))
                if (kv.Value == code && roles.ContainsKey(kv.Key)) { Grant(kv.Key); break; }
        }

        // therapist pages waiting for the headset to scan their QR: connection → the code their QR carries
        readonly Dictionary<int, string> offers = new Dictionary<int, string>();

        public string RoleOf(int id) => roles.TryGetValue(id, out var r) ? r : "unpaired";

        public void OnOpened(int id)
        {
            roles[id] = "unpaired";
            Send(id, new HelloMessage { role = "unpaired" });
        }

        public void OnClosed(int id)
        {
            roles.Remove(id);
            lastPing.Remove(id);
            offers.Remove(id);
            if (id != Controller) return;
            Controller = -1;
            scene.SetControllerConnected(false);
            if (scene.TaskState == "running")
            {
                scene.PauseTask();
                log?.Write("task.pause", "{\"reason\":\"controller_lost\"}");
            }
        }

        public void OnText(int id, string json)
        {
            CommandMessage cmd;
            try { cmd = JsonUtility.FromJson<CommandMessage>(json); }
            catch { Ack(id, null, "", false, "bad_json"); return; }
            if (cmd == null || string.IsNullOrEmpty(cmd.type)) { Ack(id, cmd, "", false, "bad_json"); return; }

            if (cmd.type == "pair") { Pair(id, cmd); return; }
            if (cmd.type == "offer")
            {
                // not a pairing attempt (nothing is checked or counted): remember the code until the headset scans it
                var c = (cmd.code ?? "").Trim();
                if (c.Length == 6) offers[id] = c; else offers.Remove(id);
                if (c.Length == 6 && c == PairCode && Controller < 0) Grant(id);
                else Ack(id, cmd, "offer", c.Length == 6, c.Length == 6 ? "" : "bad_code");
                return;
            }
            if (cmd.type == "ping") { lastPing[id] = cmd.t; return; }
            if (id != Controller) { Ack(id, cmd, cmd.type, false, RoleOf(id) == "viewer" ? "not_controller" : "not_paired"); return; }

            string error = null;
            PhysicsParams applied = null;
            GrabParams grabApplied = null;
            BubbleSettings bubbleApplied = null;
            switch (cmd.type)
            {
                case "subject.set":
                    var s = cmd.subject ?? new SubjectInfo();
                    s.subjectId = (s.subjectId ?? "").Trim();
                    if (s.subjectId.Length == 0) { error = "subject_id_required"; break; }
                    if (s.subjectId.Length > 40 || s.subjectId.IndexOfAny(new[] { '/', '\\', '.', ':' }) >= 0) { error = "subject_id_invalid"; break; }
                    if (s.age < 0 || s.age > 120) { error = "age_invalid"; break; }
                    if (scene.TaskState != "idle") { error = "task_active"; break; }
                    Subject = s;
                    log?.Begin(s);
                    scene.SetSubject(s);
                    break;
                case "calibration.start":
                    var mode = string.IsNullOrEmpty(cmd.mode) ? "both_hands" : cmd.mode;
                    if (mode != "auto" && mode != "both_hands" && mode != "one_hand" && mode != "manual") { error = "bad_mode"; break; }
                    if (scene.TaskState == "running") { scene.PauseTask(); log?.Write("task.pause", "{\"reason\":\"calibration\"}"); }
                    scene.StartCalibration(mode);
                    break;
                case "calibration.adjust":
                    scene.AdjustCalibration(Mathf.Clamp(cmd.dx, -0.2f, 0.2f), Mathf.Clamp(cmd.dy, -0.2f, 0.2f), Mathf.Clamp(cmd.dz, -0.2f, 0.2f), Mathf.Clamp(cmd.yaw, -45f, 45f));
                    break;
                case "calibration.confirm":
                    if (!scene.ConfirmCalibration(out error)) break;
                    var st = new StateMessage(); scene.FillState(st);
                    log?.Write("calibration", $"{{\"mode\":\"{st.calibrationMode}\",\"quality\":{F(st.calibrationQuality)},\"x\":{F(st.tableX)},\"y\":{F(st.tableY)},\"z\":{F(st.tableZ)},\"yaw\":{F(st.tableYaw)}}}");
                    break;
                case "calibration.cancel": scene.CancelCalibration(); break;
                case "scene.reset": scene.ResetScene(); log?.Write("scene.reset", "{}"); break;
                case "object.spawn":
                    if (scene.SpawnObject(cmd.kind, Mathf.Clamp(cmd.x, -0.5f, 0.5f), Mathf.Clamp(cmd.z, -0.4f, 0.4f)) < 0) error = "spawn_failed";
                    break;
                case "object.move":
                    if (!scene.MoveObject(cmd.objectId, Mathf.Clamp(cmd.x, -1f, 1f), Mathf.Clamp(cmd.z, -0.8f, 0.8f))) error = "no_such_object";
                    break;
                case "item.move":
                    if (!scene.MoveItem(cmd.objectId, Mathf.Clamp(cmd.x, -1f, 1f), Mathf.Clamp(cmd.z, -0.8f, 0.8f))) error = "no_such_object";
                    break;
                case "object.highlight":
                    if (!scene.Highlight(cmd.target ?? "", cmd.objectId, Mathf.Clamp(cmd.seconds <= 0 ? 6 : cmd.seconds, 1, 60))) error = "nothing_to_highlight";
                    break;
                case "targets.set":
                    var pts = cmd.points ?? new PlacedItem[0];
                    if (pts.Length > 30) { error = "too_many_targets"; break; }
                    foreach (var pt in pts) { pt.x = Mathf.Clamp(pt.x, -1f, 1f); pt.z = Mathf.Clamp(pt.z, -0.8f, 0.8f); }
                    scene.SetTargets(pts, cmd.order == "random" ? "random" : "sequence");
                    log?.Write("targets", $"{{\"count\":{pts.Length},\"order\":\"{(cmd.order == "random" ? "random" : "sequence")}\"}}");
                    break;
                case "reach.measure": scene.StartReachMeasure(cmd.hand == "left" ? "left" : "right", out error); break;
                case "trunk.settings":
                    if (cmd.trunk == null) { error = "trunk_required"; break; }
                    var tr = scene.ApplyTrunk(cmd.trunk);
                    log?.Write("trunk.settings", JsonUtility.ToJson(tr));
                    break;
                case "trunk.baseline": if (!scene.SetTrunkBaseline()) error = "calibration_required"; break;
                case "layout.save":
                case "layout.load":
                    var ln = (cmd.name ?? "").Trim();
                    if (ln.Length == 0 || ln.Length > 30 || ln.IndexOfAny(new[] { '/', '\\', '.', ':' }) >= 0) { error = "bad_name"; break; }
                    if (cmd.type == "layout.save") scene.SaveLayout(ln, out error); else scene.LoadLayout(ln, out error);
                    if (error == null) log?.Write(cmd.type, $"{{\"name\":{Quote(ln)}}}");
                    break;
                case "layout.delete": if (!scene.DeleteLayout((cmd.name ?? "").Trim())) error = "no_such_layout"; break;
                case "object.remove": if (!scene.RemoveObject(cmd.objectId)) error = "no_such_object"; break;
                case "physics.update":
                    if (cmd.physics == null) { error = "physics_required"; break; }
                    applied = scene.ApplyPhysics(cmd.physics.Clamped());
                    log?.Write("physics", JsonUtility.ToJson(applied));
                    break;
                case "instruction.show":
                    var text = (cmd.text ?? "").Trim();
                    if (text.Length == 0 || text.Length > 120) { error = "text_length"; break; }
                    scene.ShowInstruction(text, Mathf.Clamp(cmd.seconds, 0f, 600f));
                    log?.Write("instruction", $"{{\"text\":{Quote(text)}}}");
                    break;
                case "instruction.clear": scene.ClearInstruction(); break;
                case "task.start":
                    if (!scene.IsCalibrated) { error = "calibration_required"; break; }
                    if (scene.TaskState != "idle") { error = "task_active"; break; }
                    var kind = string.IsNullOrEmpty(cmd.taskKind) ? "touch" : cmd.taskKind;
                    bool lab = Formosa.MR.Labs.LabCatalog.IsLab(kind);
                    if (kind != "touch" && kind != "bubbles" && !lab) { error = "bad_task"; break; }
                    var side = cmd.side == "left" ? "left" : "right";
                    var variant = (cmd.mode ?? "").Length > 16 ? "" : cmd.mode ?? "";
                    if (kind=="equipment" && variant=="stand" && !cmd.supportConfirmed)
                    { error="support_required"; break; }
                    if (lab) scene.ConfigureLab(Mathf.Clamp(cmd.reps <= 0 ? 12 : cmd.reps, 1, 200), side, variant);
                    var tuning = (cmd.equipment ?? new Formosa.MR.Labs.EquipmentSettings()).Clamped();
                    if (kind == "equipment") scene.ConfigureEquipment(tuning);
                    if (!scene.StartTask(kind, out error)) break;
                    log?.Write("task.start", lab ? $"{{\"kind\":\"{kind}\",\"reps\":{Mathf.Clamp(cmd.reps <= 0 ? 12 : cmd.reps, 1, 200)},\"side\":\"{side}\",\"mode\":{Quote(variant)}{(kind == "equipment" ? ",\"equipment\":" + JsonUtility.ToJson(tuning) : "")}}}" : $"{{\"kind\":\"{kind}\"}}");
                    break;
                case "task.pause":
                    if (scene.TaskState != "running") { error = "not_running"; break; }
                    scene.PauseTask(); log?.Write("task.pause", "{\"reason\":\"therapist\"}");
                    break;
                case "task.resume":
                    if (scene.TaskState != "paused") { error = "not_paused"; break; }
                    scene.ResumeTask(); log?.Write("task.resume", "{}");
                    break;
                case "task.stop":
                    if (scene.TaskState == "idle") { error = "not_running"; break; }
                    var before = new StateMessage(); scene.FillState(before);
                    scene.StopTask();
                    log?.Write("task.stop", $"{{\"kind\":\"{before.taskKind}\",\"touches\":{before.touches},\"bubbles\":{before.bubble.done},\"popped\":{before.bubble.popped},\"trunkEvents\":{before.trunk.events},\"seconds\":{F(before.taskSeconds)},\"reason\":\"therapist\"}}");
                    break;
                case "bubble.settings":
                    if (cmd.bubble == null) { error = "bubble_required"; break; }
                    bubbleApplied = scene.ApplyBubbleSettings(cmd.bubble, out error);
                    if (error == null) log?.Write("bubble.settings", JsonUtility.ToJson(bubbleApplied));
                    break;
                case "bubble.cells":
                    scene.SetBubbleForbidden(cmd.cells ?? new int[0]);
                    log?.Write("bubble.cells", $"{{\"forbidden\":[{string.Join(",", cmd.cells ?? new int[0])}]}}");
                    break;
                case "bubble.next": if (!scene.ForceNextBubble(cmd.cell)) error = "bad_cell"; break;
                case "bubble.reset_q":
                    if (scene.TaskState != "idle") { error = "task_active"; break; }
                    scene.ResetBubbleLearning(); log?.Write("bubble.reset_q", "{}");
                    break;
                case "interaction.update":
                    if (cmd.grab == null) { error = "grab_required"; break; }
                    grabApplied = scene.ApplyGrab(cmd.grab.Clamped());
                    log?.Write("grab.params", JsonUtility.ToJson(grabApplied));
                    break;
                case "view.set":
                    var src = string.IsNullOrEmpty(cmd.source) ? "off" : cmd.source;
                    if (src != "off" && src != "headset" && src != "virtual") { error = "bad_source"; break; }
                    scene.SetView(src, out error);
                    break;
                default: error = "unknown_command"; break;
            }
            Ack(id, cmd, cmd.type, error == null, error ?? "", applied, grabApplied, bubbleApplied);
        }

        void Pair(int id, CommandMessage cmd)
        {
            var now = Clock();
            if (now < lockedUntil) { Send(id, new HelloMessage { role = RoleOf(id), reason = "locked" }); return; }
            if ((cmd.code ?? "").Trim() != PairCode)
            {
                if (++failed >= MaxFailedAttempts) { failed = 0; lockedUntil = now + LockSeconds; }
                Send(id, new HelloMessage { role = RoleOf(id), reason = "bad_code" });
                return;
            }
            failed = 0;
            Grant(id);
        }

        void Grant(int id)
        {
            offers.Remove(id);
            if (Controller >= 0 && Controller != id && roles.ContainsKey(Controller))
            {
                roles[Controller] = "viewer";
                Send(Controller, new HelloMessage { role = "viewer", reason = "taken_over" });
            }
            Controller = id;
            roles[id] = "controller";
            scene.SetControllerConnected(true);
            Send(id, new HelloMessage { role = "controller" });
            log?.Write("controller", "{\"paired\":true}");
        }

        /// <summary>State for one connection (null for unpaired connections).</summary>
        public string StateFor(int id)
        {
            var role = RoleOf(id);
            if (role == "unpaired") return null;
            var s = new StateMessage { role = role, hasController = Controller >= 0, subject = Subject };
            scene.FillState(s);
            s.pong = lastPing.TryGetValue(id, out var p) ? p : 0;
            return JsonUtility.ToJson(s);
        }

        public IEnumerable<int> PairedConnections()
        {
            foreach (var kv in roles) if (kv.Value != "unpaired") yield return kv.Key;
        }

        void Ack(int id, CommandMessage cmd, string command, bool ok, string error, PhysicsParams applied = null, GrabParams grab = null, BubbleSettings bubble = null) =>
            Send(id, new AckMessage { id = cmd?.id ?? "", command = command, ok = ok, error = error, physics = applied, grab = grab, bubble = bubble });

        void Send(int id, object msg) => send(id, JsonUtility.ToJson(msg));

        static string F(float v) => v.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);
        public static string Quote(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "") + "\"";
    }
}
