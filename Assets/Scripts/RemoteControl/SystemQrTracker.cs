using System.Collections.Generic;
using Meta.XR.MRUtilityKit;
using UnityEngine;

namespace Formosa.MR.RemoteControl
{
    /// <summary>
    /// Meta's system QR code tracking through MRUK (Horizon OS marker tracker). Gives the payload and the code's
    /// pose and size in the room, so the headset can frame the code where it really is. Only on while scanning.
    /// The Camera2 + ZXing scanner (<see cref="HeadsetQrScanner"/>) keeps running as a fallback.
    /// </summary>
    public sealed class SystemQrTracker
    {
        public struct Code { public string payload; public Pose pose; public Vector2 size; }

        readonly List<MRUKTrackable> codes = new();
        MRUK mruk;
        public bool Active { get; private set; }
        public bool Supported => MRUK.Instance && MRUK.Instance.QRCodeTrackingSupported;
        /// <summary>Tracking actually running (the system may refuse the configuration).</summary>
        public bool Running => Active && mruk && mruk.TrackerConfiguration.QRCodeTrackingEnabled;

        public void Begin()
        {
            mruk = MRUK.Instance;
            if (!mruk || Active) return;
            var s = mruk.SceneSettings;
            var c = s.TrackerConfiguration;
            c.QRCodeTrackingEnabled = true;
            s.TrackerConfiguration = c;
            s.TrackableAdded.AddListener(Add);
            s.TrackableRemoved.AddListener(Remove);
            Active = true;
            Debug.Log($"[SystemQrTracker] begin, supported={Supported}");
        }

        public void End()
        {
            if (!Active) return;
            Active = false;
            codes.Clear();
            if (!mruk) return;
            var s = mruk.SceneSettings;
            var c = s.TrackerConfiguration;
            c.QRCodeTrackingEnabled = false;
            s.TrackerConfiguration = c;
            s.TrackableAdded.RemoveListener(Add);
            s.TrackableRemoved.RemoveListener(Remove);
        }

        void Add(MRUKTrackable t)
        {
            if (t && t.TrackableType == OVRAnchor.TrackableType.QRCode && !codes.Contains(t)) codes.Add(t);
        }
        void Remove(MRUKTrackable t) => codes.Remove(t);

        /// <summary>The tracked code nearest the gaze direction from <paramref name="eye"/>.</summary>
        public bool TryNearest(Transform eye, out Code code)
        {
            code = default;
            float best = float.MaxValue;
            codes.RemoveAll(c => !c);
            foreach (var t in codes)
            {
                if (!t.IsTracked) continue;
                var p = t.transform.position;
                float angle = eye ? Vector3.Angle(eye.forward, p - eye.position) : 0;
                if (angle >= best) continue;
                best = angle;
                var rect = t.PlaneRect ?? new Rect(-.05f, -.05f, .1f, .1f);
                code = new Code
                {
                    payload = t.MarkerPayloadString ?? "",
                    pose = new Pose(t.transform.TransformPoint(rect.center), t.transform.rotation),
                    size = rect.size,
                };
            }
            return best < float.MaxValue;
        }
    }
}
