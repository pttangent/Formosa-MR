using Formosa.MR.HandTracking;
using UnityEngine;

namespace Formosa.MR.Labs
{
    /// <summary>
    /// A free push button on the table: a base and a cap that goes down under a fingertip or palm, clicks at the
    /// bottom of its travel and re-arms only after it has come back up. Lives on a kinematic body so the
    /// therapist can drag it like any other object.
    /// </summary>
    public sealed class PushButton : MonoBehaviour
    {
        public const float Radius = .03f, Travel = .012f, CapHeight = .018f;
        public IHandSource hands;
        public int Presses { get; private set; }
        Transform cap;
        Renderer capR;
        bool armed = true;
        float depth;

        public static PushButton Build(GameObject root, IHandSource hands)
        {
            var b = root.AddComponent<PushButton>();
            b.hands = hands;
            Fx.Make(PrimitiveType.Cylinder, root.transform, new Vector3(0, .006f, 0), new Vector3(Radius * 2.6f, .006f, Radius * 2.6f), Palette.Sand, true);
            var cap = Fx.Make(PrimitiveType.Cylinder, root.transform, Vector3.zero, new Vector3(Radius * 2, CapHeight * .5f, Radius * 2), Palette.Orange);
            b.cap = cap.transform; b.capR = cap.GetComponent<Renderer>();
            SoundingPart.Attach(cap, PrimitiveType.Cylinder, SurfaceAudio.Sound.Polymer).mechanism = true;
            b.Place();
            return b;
        }

        void Place() { if (cap) cap.localPosition = new Vector3(0, .012f + CapHeight * .5f - depth, 0); }

        /// <summary>How far a hand point pushes the cap down (m).</summary>
        float Push(Vector3 world, float radius)
        {
            var p = transform.InverseTransformPoint(world);
            if (new Vector2(p.x, p.z).magnitude > Radius + radius * .5f) return 0;
            float top = .012f + CapHeight;
            return Mathf.Clamp(top - (p.y - radius), 0, Travel);
        }

        void Update() => Step(Time.deltaTime);

        public void Step(float dt)
        {
            float want = 0;
            if (hands != null)
                for (int i = 0; i < 2; i++)
                    if (hands.TryGetHand((Side)i, out var h))
                        want = Mathf.Max(want, Mathf.Max(Push(h.indexTip, .009f), Push(h.palm, .02f)));
            // Springs back slower than it is pushed.
            depth = want > depth ? want : Mathf.MoveTowards(depth, want, dt * .08f);
            Place();
            if (armed && depth >= Travel * .9f)
            {
                armed = false; Presses++;
                Fx.Click(cap.position);
                Fx.Tint(capR, Palette.Teal);
            }
            else if (!armed && depth <= Travel * .3f) { armed = true; Fx.Tint(capR, Palette.Orange); }
        }
    }
}
