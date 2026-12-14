using System;
using System.Collections.Generic;
using Formosa.MR.HandPhysics;
using Formosa.MR.HandTracking;
using UnityEngine;

namespace Formosa.MR.Labs
{
    /// <summary>
    /// Free hand-tracked physics sandbox. Loose parts are ordinary rigidbodies. Parts that belong to a
    /// mechanism (crank, wheel, rotator, slider, spring button) are articulation links: reduced-coordinate
    /// joints keep them on their axle or rail whatever pushes them, so nothing can be pulled off the frame.
    /// A part is only taken when the hand really holds it (fingers wrapped round it, or thumb and index on
    /// opposite faces). Nothing snaps, aligns or moves toward a target on its own.
    /// </summary>
    public abstract class PhysicalLab : Lab
    {
        protected enum Mount { Loose, Axle, Rail, Button }
        [Flags] protected enum Grasp { None = 0, Grip = 1, Pinch = 2, Any = 3 }

        protected sealed class PartBody
        {
            public Rigidbody rb;            // loose parts
            public ArticulationBody ab;     // mechanism parts
            public Transform t;
            public Mount mount;
            public Grasp grasp = Grasp.Grip;
            public Collider[] contacts, handles;
            public Vector3 axis, origin, reference;
            public float previous, swept, dwell, cap, sign = 1, command;
            public int station, pending;
            public bool moving;
            public Vector3 Position => t.position;
            public Quaternion Rotation => t.rotation;
            public bool Ready => ab && ab.dofCount > 0;
            public float Joint => Ready ? ab.jointPosition[0] : 0;          // rad or m
            public float JointSpeed
            {
                get => Ready ? ab.jointVelocity[0] : 0;
                set { if (Ready) ab.jointVelocity = new ArticulationReducedSpace(value); }
            }
        }
        protected readonly List<PartBody> parts = new();
        Transform frame;

        /// <summary>Difficulty; equipment settings for every physical lab.</summary>
        protected EquipmentSettings Tuning => ctx?.equipment ?? new EquipmentSettings();

        protected PartBody Register(Transform t, Mount mount, float mass, Vector3 axis = default)
        {
            var rb = t.gameObject.AddComponent<Rigidbody>();
            rb.mass = mass;
            rb.useGravity = true;
            rb.solverIterations = 16;
            rb.solverVelocityIterations = 8;
            rb.maxDepenetrationVelocity = .85f;
            rb.maxAngularVelocity = 19;
            rb.angularDamping = .4f;
            rb.linearDamping = .04f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            var contacts = t.GetComponentsInChildren<Collider>();
            var part = new PartBody { rb = rb, t = t, mount = mount, origin = t.position, axis = t.TransformDirection(axis),
                contacts = contacts, handles = contacts, cap = 1.5f,
                reference = axis == Vector3.up ? Vector3.forward : Vector3.up };
            parts.Add(part);
            return part;
        }

        /// <summary>
        /// A revolute (Axle) or prismatic (Rail, Button) link on an immovable frame. Limits are degrees for
        /// an axle and metres for a rail; lower == upper means unlimited rotation.
        /// </summary>
        protected PartBody Joint(Transform t, Mount mount, float mass, Vector3 localAxis, float lower, float upper, float cap)
        {
            if (!frame)
            {
                frame = new GameObject("Frame").transform;
                frame.SetParent(root, false);
                var fixedBase = frame.gameObject.AddComponent<ArticulationBody>();
                fixedBase.immovable = true;
                fixedBase.useGravity = false;
            }
            var worldAxis = t.TransformDirection(localAxis).normalized;
            t.SetParent(frame, true);
            var ab = t.gameObject.AddComponent<ArticulationBody>();
            ab.useGravity = false;
            ab.mass = mass;
            ab.jointType = mount == Mount.Axle ? ArticulationJointType.RevoluteJoint : ArticulationJointType.PrismaticJoint;
            ab.anchorPosition = Vector3.zero;
            ab.anchorRotation = Quaternion.FromToRotation(Vector3.right, t.InverseTransformDirection(worldAxis).normalized);
            var drive = ab.xDrive;
            drive.lowerLimit = lower;
            drive.upperLimit = upper;
            if (mount == Mount.Button)
            {
                drive.stiffness = 600; drive.damping = 12; drive.forceLimit = 60; drive.target = 0;
            }
            ab.xDrive = drive;
            if (mount == Mount.Axle) ab.twistLock = lower < upper ? ArticulationDofLock.LimitedMotion : ArticulationDofLock.FreeMotion;
            else ab.linearLockX = ArticulationDofLock.LimitedMotion;
            ab.jointFriction = .05f;
            ab.linearDamping = .05f;
            ab.angularDamping = .05f;
            ab.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            var contacts = t.GetComponentsInChildren<Collider>();
            var part = new PartBody { ab = ab, t = t, mount = mount, origin = t.position, axis = worldAxis, cap = cap,
                contacts = contacts, handles = contacts, grasp = mount == Mount.Button ? Grasp.None : Grasp.Grip,
                reference = Mathf.Abs(Vector3.Dot(localAxis.normalized, Vector3.up)) > .9f ? Vector3.forward : Vector3.up };
            parts.Add(part);
            return part;
        }

        protected abstract void Observe(PartBody part, bool held, float dt);

        sealed class Hold
        {
            public PartBody part;
            public HandContactRig rig;
            public bool pinch;
            public float lost;
            public Vector3 at, offset, desired;
            public Quaternion relative, rotation;
            PartBody leaving;
            HandContactRig leavingRig;
            public void Restore(bool force = false)
            {
                if (leaving == null) return;
                if (leaving.t)
                {
                    if (!force && leavingRig.Intersects(leaving.contacts)) return;
                    leavingRig.Ignore(leaving.contacts, false);
                }
                leaving = null;
                leavingRig = null;
            }
            public void Release(bool force = false)
            {
                // Stop applying force at once. Re-enable the solid skin only once the fingers
                // have cleared the piece, avoiding a false ejection impulse.
                if (force || part != null) Restore(true);
                if (part != null && part.t && rig != null)
                {
                    leaving = part;
                    leavingRig = rig;
                    Restore(force);
                }
                part = null;
                rig = null;
                lost = 0;
            }
        }
        readonly Hold[] hands = { new(), new() };
        public bool IsHolding => hands[0].part != null || hands[1].part != null;
        public int Slips { get; private set; }
        public override void Pause()
        {
            foreach (var hand in hands) hand.Release(true);
            base.Pause();
        }
        public override void End()
        {
            foreach (var hand in hands) hand.Release(true);
            if (root) root.gameObject.SetActive(false);
            frame = null;
            base.End();
        }

        // ------------------------------------------------------------ grasp recognition

        static float Gap(Collider[] cols, Vector3 p, out Vector3 at)
        {
            float best = float.MaxValue;
            at = p;
            foreach (var c in cols)
            {
                if (!c || !c.enabled || c is MeshCollider) continue;
                var q = c.ClosestPoint(p);
                float d = (q - p).sqrMagnitude;
                if (d < best) { best = d; at = q; }
            }
            return best == float.MaxValue ? float.MaxValue : Mathf.Sqrt(best);
        }

        /// <summary>
        /// Fingers (index to little) whose middle, distal or tip segment lies on the part and whose tip curls
        /// past the face the palm rests on, i.e. the part sits inside the closed hand.
        /// </summary>
        internal static int Wrapped(HandSample h, Collider[] cols, Vector3 palmContact, float reach, float depth)
        {
            var n = palmContact - h.palm;
            bool inside = n.sqrMagnitude < 1e-8f;
            if (!inside) n.Normalize();
            int count = 0;
            for (int i = 1; i < 5; i++)
            {
                var f = h.Finger(i);
                if (!f.tracked) continue;
                float g = Mathf.Min(Gap(cols, f.tip, out _), Mathf.Min(Gap(cols, f.distal, out _), Gap(cols, f.middle, out _)));
                if (g > reach) continue;
                if (!inside && Vector3.Dot(f.tip - palmContact, n) < depth) continue;
                count++;
            }
            return count;
        }

        /// <summary>Thumb and index tips on the part, on opposite faces.</summary>
        internal static bool Pinched(HandSample h, Collider[] cols, float reach)
        {
            if (!h.thumb.tracked || !h.index.tracked) return false;
            float a = Gap(cols, h.thumb.tip, out var ca), b = Gap(cols, h.index.tip, out var cb);
            if (a > reach || b > reach) return false;
            if (a < .001f || b < .001f) return true;
            return Vector3.Dot(h.thumb.tip - ca, h.index.tip - cb) < 0;
        }

        bool Takes(HandSample s, PartBody p, bool pinch, out Vector3 contact)
        {
            contact = default;
            if (p.handles == null || (p.grasp & (pinch ? Grasp.Pinch : Grasp.Grip)) == 0) return false;
            if (pinch)
            {
                if (!Pinched(s, p.handles, .012f)) return false;
                Gap(p.handles, s.pinchPoint, out contact);
                return true;
            }
            if (Gap(p.handles, s.palm, out contact) > .035f) return false;
            return Wrapped(s, p.handles, contact, .02f, .004f) >= 3;
        }

        bool Keeps(HandSample s, PartBody p, bool pinch)
        {
            if (pinch) return Pinched(s, p.handles, .02f);
            if (Gap(p.handles, s.palm, out var contact) > .05f) return false;
            return Wrapped(s, p.handles, contact, .03f, -.01f) >= 2;
        }

        void Sample(int i, HandContactRig rig, float dt)
        {
            var hand = hands[i];
            hand.Restore();
            if (ctx.hands == null || !ctx.hands.TryGetHand((Side)i, out var sample)) { hand.Release(); return; }
            var g = ctx.grab;
            // Raw thresholds: the sandbox has no assisted grab.
            bool holding = hand.part != null;
            bool grip = g.allowGrip && sample.grip >= g.gripThreshold * (holding && !hand.pinch ? g.releaseRatio : 1);
            bool pinch = g.allowPinch && sample.pinch >= g.pinchThreshold * (holding && hand.pinch ? g.releaseRatio : 1);
            if (holding)
            {
                bool ok = (hand.pinch ? pinch : grip) && hand.part.t && Keeps(sample, hand.part, hand.pinch);
                hand.lost = ok ? 0 : hand.lost + dt;
                if (hand.lost > .12f || !(hand.pinch ? pinch : grip)) { hand.Release(); return; }
            }
            if (!grip && !pinch) return;
            var rotation = Quaternion.Dot(sample.rotation, sample.rotation) > .5f ? sample.rotation : Quaternion.identity;
            if (hand.part == null)
            {
                // Capture the point actually held. No reach extension or pull to a centre.
                float best = float.MaxValue;
                foreach (var p in parts)
                {
                    if (p.grasp == Grasp.None) continue;
                    foreach (bool tips in new[] { true, false })
                    {
                        if (tips ? !pinch : !grip) continue;
                        if (!Takes(sample, p, tips, out var contact)) continue;
                        var from = tips ? sample.pinchPoint : sample.palm;
                        float d = (contact - from).sqrMagnitude;
                        if (d >= best) continue;
                        best = d;
                        hand.part = p;
                        hand.pinch = tips;
                        hand.at = Quaternion.Inverse(p.Rotation) * (contact - p.Position);
                        hand.offset = contact - from;
                    }
                }
                if (hand.part == null) return;
                hand.Restore(true);
                hand.relative = Quaternion.Inverse(rotation) * hand.part.Rotation;
                hand.rig = rig;
                hand.lost = 0;
                rig?.Ignore(hand.part.contacts, true);
            }
            hand.desired = (hand.pinch ? sample.pinchPoint : sample.palm) + hand.offset;
            hand.rotation = rotation * hand.relative;
        }

        Vector3 Held(Hold h) => h.part.Position + h.part.Rotation * h.at;

        // The part lagged too far behind: moving faster than its resistance allows breaks the grip.
        bool Slipped(Hold h)
        {
            if (Vector3.Distance(h.desired, Held(h)) <= Tuning.SlipDistance) return false;
            h.Release();
            Slips++;
            Misses++;
            ctx.say("太快了，放慢並握穩", 2);
            return true;
        }

        public void PhysicsStep(float dt, HandContactRig[] rigs = null)
        {
            if (State != "running" || Step == "fit" || dt <= 0) return;
            for (int i = 0; i < 2; i++) Sample(i, rigs?[i], dt);
            var tuning = Tuning;
            float scale = tuning.SpeedScale;
            foreach (var p in parts)
            {
                if (!p.t) continue;
                var a = hands[0].part == p ? hands[0] : null;
                var b = hands[1].part == p ? hands[1] : null;
                if (a != null && Slipped(a)) a = null;
                if (b != null && Slipped(b)) b = null;
                Observe(p, a != null || b != null, dt);
                float rate = Mathf.Min(80, .9f / dt);
                if (p.ab)
                {
                    if (p.mount == Mount.Button) continue;
                    float cap = p.cap * scale, speed = p.JointSpeed * p.sign;
                    if (a == null && b == null)
                    {
                        // Coasting dies away faster against higher resistance; pushes are capped too.
                        p.command = 0;
                        speed = Mathf.Clamp(speed * Mathf.Exp(-dt * (1.5f + 10 * tuning.resistance)), -cap, cap);
                        p.JointSpeed = speed * p.sign;
                        continue;
                    }
                    if (a == null) { a = b; b = null; }
                    float error, lever;
                    if (p.mount == Mount.Axle)
                    {
                        error = Twist(p, a, out lever);
                        if (b != null) { error = (error + Twist(p, b, out float l2)) * .5f; lever = Mathf.Max(lever, l2); }
                        error *= Mathf.Deg2Rad;
                    }
                    else
                    {
                        error = Vector3.Dot(a.desired - Held(a), p.axis);
                        lever = 1;
                    }
                    // Breakaway: a resting part needs a real lead from the hand before it moves.
                    if (Mathf.Abs(speed) < .05f && Mathf.Abs(error) * lever < tuning.DeadZone) error = 0;
                    p.command = Mathf.Clamp(error * rate, -cap, cap);
                    p.JointSpeed = p.command * p.sign;
                    continue;
                }
                if (a == null && b == null) continue;
                if (a == null) { a = b; b = null; }
                Carry(p, a, b, rate, p.cap * scale, dt);
            }
        }

        void Carry(PartBody p, Hold a, Hold b, float rate, float cap, float dt)
        {
            var rb = p.rb;
            Quaternion target = a.rotation;
            Vector3 anchor = a.at, aim = a.desired;
            if (b != null)
            {
                var span = b.at - a.at;
                if (span.magnitude > .025f && (b.desired - a.desired).magnitude > .025f)
                    target = Quaternion.FromToRotation(rb.rotation * span, b.desired - a.desired) * rb.rotation;
                aim = (aim + b.desired) * .5f;
                anchor = (anchor + b.at) * .5f;
            }
            var q = target * Quaternion.Inverse(rb.rotation);
            q.ToAngleAxis(out float degrees, out var axis);
            var spin = Mathf.Abs(degrees) < .001f || !float.IsFinite(axis.x) ? Vector3.zero :
                Vector3.ClampMagnitude(axis * (Mathf.DeltaAngle(0, degrees) * Mathf.Deg2Rad * rate), 16);
            var goal = aim - target * anchor;
            var velocity = Vector3.ClampMagnitude((goal - rb.position) * rate, cap);
            rb.AddForce(velocity - rb.linearVelocity - Physics.gravity * dt, ForceMode.VelocityChange);
            rb.AddTorque(spin - rb.angularVelocity, ForceMode.VelocityChange);
        }

        /// <summary>Signed rotation (deg) the hand asks of an axle; lever is the grasp radius (m).</summary>
        float Twist(PartBody p, Hold hand, out float lever)
        {
            if (UsesRoll) { lever = .03f; return Roll(p, hand.rotation); }
            var from = Vector3.ProjectOnPlane(p.Rotation * hand.at, p.axis);
            var to = Vector3.ProjectOnPlane(hand.desired - p.Position, p.axis);
            lever = Mathf.Max(.02f, from.magnitude);
            return Vector3.SignedAngle(from, to, p.axis);
        }

        /// <summary>
        /// Rotation about the joint axis from the frame's reference direction (deg). Also fixes the
        /// velocity sign convention the first time the part visibly answers a command.
        /// </summary>
        protected float Angle(PartBody part, float dt)
        {
            float now = Vector3.SignedAngle(root.TransformDirection(part.reference), part.Rotation * part.reference, part.axis);
            float rate = Mathf.DeltaAngle(part.previous, now) / Mathf.Max(dt, 1e-4f);
            if (Mathf.Abs(part.command) > .5f && Mathf.Abs(rate) > 10 && Mathf.Sign(rate) != Mathf.Sign(part.command))
                part.sign = -part.sign;
            return now;
        }

        protected float Along(PartBody part, float dt, float previous)
        {
            float now = Vector3.Dot(part.Position - part.origin, part.axis);
            float rate = (now - previous) / Mathf.Max(dt, 1e-4f);
            if (Mathf.Abs(part.command) > .05f && Mathf.Abs(rate) > .02f && Mathf.Sign(rate) != Mathf.Sign(part.command))
                part.sign = -part.sign;
            return now;
        }

        // Forearm rotation: swing-twist keeps wrist roll even when the palm faces the shaft.
        protected static float Roll(PartBody p, Quaternion handRotation)
        {
            var q = handRotation * Quaternion.Inverse(p.Rotation);
            float s = Vector3.Dot(new Vector3(q.x, q.y, q.z), p.axis);
            return Mathf.DeltaAngle(0, 2 * Mathf.Atan2(s, q.w) * Mathf.Rad2Deg);
        }

        /// <summary>Axle turned by wrist roll (forearm rotator) rather than by moving the grip round the axle.</summary>
        protected bool UsesRoll;
    }
}
