using System.IO;
using System.Linq;
using System.Threading;
using Formosa.MR.Rehabilitation;
using Formosa.MR.RemoteControl;
using UnityEngine;

// Diagnostic, not part of the build: runs the real session + scene logic headless against the deployed cloud relay
// so the MR Control Web can be driven end to end without a headset.
//   scripts/scene.sh RelaySmoke.Run   → URL + code in Logs/ci/relay-smoke.txt, serves for RELAY_SMOKE_SECONDS (default 180)
public static class RelaySmoke
{
    public static void Run()
    {
        var root = new GameObject("smoke");
        var ctrl = root.AddComponent<RehabSceneController>();
        ctrl.tableAnchor = new GameObject("table").transform; ctrl.tableAnchor.SetParent(root.transform);
        ctrl.tableVisual = new GameObject("visual"); ctrl.tableVisual.transform.SetParent(ctrl.tableAnchor);
        ctrl.objectsRoot = new GameObject("objects").transform; ctrl.objectsRoot.SetParent(root.transform);
        ctrl.target = GameObject.CreatePrimitive(PrimitiveType.Cylinder).transform; ctrl.target.SetParent(root.transform);
        ctrl.head = new GameObject("head").transform; ctrl.head.SetParent(root.transform); ctrl.head.position = new Vector3(0, 1.2f, 0);
        ctrl.LayoutDirectory = Path.Combine("Logs", "relay-smoke-layouts");
        ctrl.Init();

        var relay = new CloudRelay(RelayConfig.BaseUrl, CloudRelay.NewToken(14), CloudRelay.NewToken(24));
        var session = new RehabSession(ctrl, null, (id, json) => relay.SendText(id, json));
        session.Clock = () => (float)System.DateTime.Now.TimeOfDay.TotalSeconds;
        relay.Start();
        var url = CloudRelay.PageUrl(RelayConfig.BaseUrl, relay.Room, session.PairCode);
        Directory.CreateDirectory("Logs/ci");
        File.WriteAllText("Logs/ci/relay-smoke.txt", url + "\n" + session.PairCode + "\n");
        Debug.Log("[RelaySmoke] " + url);

        int seconds = int.TryParse(System.Environment.GetEnvironmentVariable("RELAY_SMOKE_SECONDS"), out var s) ? s : 180;
        var until = System.DateTime.Now.AddSeconds(seconds);
        float next = 0, t = 0;
        while (System.DateTime.Now < until)
        {
            while (relay.Inbox.TryDequeue(out var e))
            {
                if (e.Kind == ControlServer.EventKind.Opened) session.OnOpened(e.ConnectionId);
                else if (e.Kind == ControlServer.EventKind.Text) session.OnText(e.ConnectionId, e.Text);
                else session.OnClosed(e.ConnectionId);
            }
            t += 0.05f;
            ctrl.TickTask(0.05f); ctrl.TickAssist(t, 0.05f);
            if (t >= next) { next = t + 0.2f; foreach (var id in session.PairedConnections().ToArray()) relay.SendText(id, session.StateFor(id)); }
            File.WriteAllText("Logs/ci/relay-smoke-status.txt", $"relay={relay.Status} err={relay.LastError} paired={session.PairedConnections().Count()}\n");
            Thread.Sleep(50);
        }
        relay.Dispose();
        Object.DestroyImmediate(root);
    }
}
