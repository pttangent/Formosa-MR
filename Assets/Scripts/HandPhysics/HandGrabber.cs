using System;
using Formosa.MR.HandTracking;
using UnityEngine;

namespace Formosa.MR.HandPhysics
{
    /// <summary>Remote-tunable grab conditions, so a weak or spastic hand can still pick things up.</summary>
    [Serializable]
    public class GrabParams
    {
        public bool allowPinch = true;
        public bool allowGrip = true;
        public float pinchThreshold = 0.7f;   // 0..1 pinch strength to start a pinch grab
        public float gripThreshold = 0.6f;    // 0..1 finger curl to start a whole-hand grab
        public float releaseRatio = 0.9f;     // release once strength < threshold * ratio (hysteresis)
        public float grabRadius = 0.04f;      // m around the pinch point / palm
        public bool assist;                   // auxiliary mode: easier thresholds and a larger reach

        public GrabParams Clamped() => new GrabParams
        {
            allowPinch = allowPinch, allowGrip = allowGrip || !allowPinch, assist = assist,
            pinchThreshold = Mathf.Clamp(pinchThreshold, 0.2f, 1f),
            gripThreshold = Mathf.Clamp(gripThreshold, 0.2f, 1f),
            releaseRatio = Mathf.Clamp(releaseRatio, 0.2f, 0.95f),
            grabRadius = Mathf.Clamp(grabRadius, 0.02f, 0.12f),
        };

        public float EffectivePinch => assist ? pinchThreshold * 0.6f : pinchThreshold;
        public float EffectiveGrip => assist ? gripThreshold * 0.6f : gripThreshold;
        public float EffectiveRadius => assist ? grabRadius * 2f : grabRadius;
    }

    /// <summary>
    /// Physics grab for one hand. A held body is driven by velocity toward the hand (not parented), so it still collides
    /// with the table and other objects and keeps its throw velocity on release. Pinch grabs hold at the pinch point,
    /// whole-hand grabs at the palm. Call <see cref="Step"/> from FixedUpdate.
    /// </summary>
    public sealed class HandGrabber
    {
        public readonly Side side;
        public Rigidbody Held { get; private set; }
        public string Mode { get; private set; } = "";   // pinch | grip
        public int Grabs { get; private set; }
        /// <summary>When set, only bodies under this transform can be taken (free objects, not level parts).</summary>
        public Transform only;
        public event Action<HandGrabber, Rigidbody> Grabbed, Released;

        Vector3 localPos; Quaternion localRot;
        bool hadGravity;
        readonly Collider[] hits = new Collider[80];
        const float MaxSpeed = 3f, MaxAngular = 20f;

        public HandGrabber(Side side) { this.side = side; }

        public void Step(IHandSource hands, GrabParams p, float dt, int layerMask = ~0)
        {
            bool tracked = hands.TryGetHand(side, out var h);
            if (Held != null)
            {
                if (!tracked || Strength(h, Mode) < (Mode == "pinch" ? p.EffectivePinch : p.EffectiveGrip) * p.releaseRatio) { Release(); return; }
                Drive(Anchor(h, Mode), h.rotation, dt);
                return;
            }
            if (!tracked) return;

            string mode = null;
            if (p.allowPinch && h.pinch >= p.EffectivePinch) mode = "pinch";
            else if (p.allowGrip && h.grip >= p.EffectiveGrip) mode = "grip";
            if (mode == null) return;

            var at = Anchor(h, mode);
            var body = Nearest(at, p.EffectiveRadius, layerMask);
            if (body == null) return;
            Held = body; Mode = mode; Grabs++;
            var inv = Quaternion.Inverse(h.rotation);
            localPos = inv * (body.position - at);
            localRot = inv * body.rotation;
            hadGravity = body.useGravity;
            body.useGravity = false;
            Grabbed?.Invoke(this, body);
        }

        public void Release()
        {
            if (Held == null) return;
            var b = Held; Held = null;
            b.useGravity = hadGravity;
            b.linearVelocity = Vector3.ClampMagnitude(b.linearVelocity, MaxSpeed);
            Released?.Invoke(this, b);
            Mode = "";
        }

        static float Strength(HandSample h, string mode) => mode == "pinch" ? h.pinch : h.grip;
        static Vector3 Anchor(HandSample h, string mode) => mode == "pinch" ? h.pinchPoint : h.palm;

        void Drive(Vector3 anchor, Quaternion handRot, float dt)
        {
            var targetPos = anchor + handRot * localPos;
            var targetRot = handRot * localRot;
            Held.linearVelocity = Vector3.ClampMagnitude((targetPos - Held.position) / Mathf.Max(dt, 1e-3f), MaxSpeed);
            (targetRot * Quaternion.Inverse(Held.rotation)).ToAngleAxis(out var angle, out var axis);
            if (angle > 180f) angle -= 360f;
            Held.angularVelocity = float.IsInfinity(axis.x) || Mathf.Abs(angle) < 0.01f
                ? Vector3.zero
                : Vector3.ClampMagnitude(axis * (angle * Mathf.Deg2Rad / Mathf.Max(dt, 1e-3f)), MaxAngular);
        }

        Rigidbody Nearest(Vector3 at, float radius, int mask)
        {
            int n = Physics.OverlapSphereNonAlloc(at, radius, hits, mask, QueryTriggerInteraction.Ignore);
            Rigidbody best = null; float bestD = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                var rb = hits[i].attachedRigidbody;
                if (rb == null || rb.isKinematic || only && !rb.transform.IsChildOf(only)) continue;
                float d = (hits[i].ClosestPoint(at) - at).sqrMagnitude;
                if (d < bestD) { bestD = d; best = rb; }
            }
            return best;
        }
    }
}
