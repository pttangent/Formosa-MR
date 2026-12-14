using System.Collections.Generic;
using Meta.XR;
using Meta.XR.MRUtilityKit;
using UnityEngine;

namespace Formosa.MR.Rehabilitation
{
    /// <summary>
    /// Runs the automatic table search on the headset: MRUK scene tables if the room was scanned in Space Setup,
    /// otherwise ~1.5 s of depth raycasts. Reports through <see cref="OnResult"/> (null when nothing was found).
    /// </summary>
    public sealed class TableDetector : MonoBehaviour
    {
        public Transform head;
        public EnvironmentRaycastManager raycaster;
        public float depthSeconds = 2.5f;   // the depth API needs a moment to warm up

        public System.Action<TableDetection.Result?, string> OnResult;   // result, failure reason
        public bool Busy { get; private set; }
        public string Status { get; private set; } = "";

        readonly List<Vector3> points = new List<Vector3>(), normals = new List<Vector3>();
        float until;

        public void Detect()
        {
            Busy = true; points.Clear(); normals.Clear();
            var hp = new Pose(head.position, head.rotation);
            if (TryScene(hp, out var r)) { Finish(r, null); return; }
            if (raycaster == null || !EnvironmentRaycastManager.IsSupported) { Finish(null, "no_scene_no_depth"); return; }
            raycaster.enabled = true;
            Status = "depth";
            until = Time.time + depthSeconds;
        }

        bool TryScene(Pose hp, out TableDetection.Result r)
        {
            r = default;
            var room = MRUK.Instance != null && MRUK.Instance.IsInitialized ? MRUK.Instance.GetCurrentRoom() : null;
            if (room == null) return false;
            var tables = new List<TableDetection.SceneTable>();
            foreach (var a in room.Anchors)
                if (a.HasAnyLabel(MRUKAnchor.SceneLabels.TABLE) && a.PlaneRect.HasValue)
                {
                    var rect = a.PlaneRect.Value;
                    var centre = a.transform.TransformPoint(rect.center);
                    tables.Add(new TableDetection.SceneTable { pose = new Pose(centre, a.transform.rotation), size = rect.size });
                }
            return TableDetection.FromSceneTables(tables, hp, out r);
        }

        void Update()
        {
            if (!Busy || Status != "depth") return;
            var hp = new Pose(head.position, head.rotation);
            foreach (var dir in TableDetection.FanDirections(hp))
                if (raycaster.Raycast(new Ray(hp.position, dir), out var hit, 2.5f) && hit.status == EnvironmentRaycastHitStatus.Hit && hit.normalConfidence > 0.5f)
                {
                    points.Add(hit.point); normals.Add(hit.normal);
                }
            if (Time.time < until) return;
            if (TableDetection.FromDepthHits(points, normals, hp, out var r)) Finish(r, null);
            else Finish(null, "no_surface");
        }

        void Finish(TableDetection.Result? r, string reason)
        {
            Busy = false; Status = "";
            if (raycaster) raycaster.enabled = false;
            OnResult?.Invoke(r, reason);
        }
    }
}
