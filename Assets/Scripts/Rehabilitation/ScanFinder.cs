using Formosa.MR.Labs;
using Formosa.MR.RemoteControl;
using UnityEngine;

namespace Formosa.MR.Rehabilitation
{
    /// <summary>
    /// Viewfinder for scanning the therapist's pairing QR. While searching it is a thin open frame where the
    /// passthrough camera looks (just ahead of the gaze, no panel behind it). Once Meta's system tracker sees a
    /// code, the frame moves onto the code itself in the room: teal while reading, red for a code that is not
    /// a pairing code, green when accepted.
    /// </summary>
    public sealed class ScanFinder : MonoBehaviour
    {
        public Transform head;
        public SessionHost host;
        public const float Distance = .55f, Size = .22f;
        public float distance = Distance, size = Size;

        static readonly Color Search = new Color32(0xFD, 0x8D, 0x33, 0xFF), Reading = new Color32(0x2F, 0xA8, 0x9A, 0xFF),
            Wrong = new Color32(0xF2, 0x41, 0x4F, 0xFF), Done = new Color32(0x28, 0xB4, 0x63, 0xFF);
        readonly Renderer[] bars = new Renderer[8];
        Transform frame;
        float shownSize, okUntil;
        bool wasScanning;
        public bool Visible => frame && frame.gameObject.activeSelf;
        public bool OnCode { get; private set; }

        void Awake()
        {
            frame = new GameObject("Frame").transform;
            frame.SetParent(transform, false);
            for (int i = 0; i < 8; i++)
                bars[i] = Fx.Make(PrimitiveType.Cube, frame, Vector3.zero, Vector3.one, Search, false, true).GetComponent<Renderer>();
            frame.gameObject.SetActive(false);
        }

        void Layout(float side)
        {
            // Four L-shaped corners, each arm a third of the side, 6 mm thick.
            float h = side * .5f, arm = side / 3f, t = .006f;
            for (int c = 0; c < 4; c++)
            {
                float sx = c % 2 == 0 ? -1 : 1, sy = c < 2 ? -1 : 1;
                var a = bars[c * 2].transform; var b = bars[c * 2 + 1].transform;
                a.localPosition = new Vector3(sx * (h - arm * .5f), sy * h, 0); a.localScale = new Vector3(arm, t, t);
                b.localPosition = new Vector3(sx * h, sy * (h - arm * .5f), 0); b.localScale = new Vector3(t, arm, t);
            }
        }

        void Tint(Color c) { foreach (var r in bars) Fx.Tint(r, c); }

        void LateUpdate()
        {
            bool scanning = host && host.Scanning;
            if (wasScanning && !scanning && host && host.CodeState == "ok") okUntil = Time.unscaledTime + 1.2f;
            wasScanning = scanning;
            bool show = head && (scanning || Time.unscaledTime < okUntil);
            frame.gameObject.SetActive(show);
            if (!show) { OnCode = false; return; }

            float want;
            if (host.CodeInView)
            {
                // On the real code: world-locked to where the system tracks it.
                var code = host.ViewCode;
                OnCode = true;
                want = Mathf.Max(code.size.x, code.size.y) + .03f;
                transform.SetPositionAndRotation(code.pose.position, code.pose.rotation);
                Tint(Time.unscaledTime < okUntil ? Done : host.CodeState == "wrong" ? Wrong : Reading);
            }
            else
            {
                // Searching: where the passthrough camera points, eased so it does not jitter.
                OnCode = false;
                want = size;
                var p = head.position + head.forward * distance;
                var r = Quaternion.LookRotation(p - head.position, Vector3.up);
                float k = 1 - Mathf.Exp(-Time.unscaledDeltaTime * 10f);
                transform.SetPositionAndRotation(Vector3.Lerp(transform.position, p, k), Quaternion.Slerp(transform.rotation, r, k));
                Tint(Time.unscaledTime < okUntil ? Done : Search);
                want *= 1 + .03f * Mathf.Sin(Time.unscaledTime * 4f);
            }
            if (Mathf.Abs(want - shownSize) > .0005f) { shownSize = want; Layout(want); }
        }
    }
}
