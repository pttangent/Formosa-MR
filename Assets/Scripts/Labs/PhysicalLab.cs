using System;
using System.Collections.Generic;
using Formosa.MR.HandPhysics;
using Formosa.MR.HandTracking;
using UnityEngine;

namespace Formosa.MR.Labs
{
    /// <summary>
    /// Physics-hand sandbox, built the way hand-physics games are:
    /// <list type="bullet">
    /// <item>Each hand has a physics body that the tracked hand pulls with a bounded force (hand strength).</item>
    /// <item>A clear grasp (closed hand wrapped round a handle, or thumb and index on opposite faces) joins that body to
    /// the part with a joint at the point held. The rendered hand follows the physics body, so it stays on the handle.</item>
    /// <item>Mechanisms are articulation joints on a fixed frame. Two hands on one crank both pull on the same shaft and
    /// hold each other back. Resistance is real joint friction and damping, not a scripted speed.</item>
    /// <item>Opening the hand (or parting thumb and index) releases at once. A tracked hand that gets far from its
    /// physics hand also lets go, counted as a slip.</item>
    /// </list>
    /// Nothing snaps, aligns or moves toward a target on its own.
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
            public bool spinHandle;         // a sleeve that turns on its pin: the hand joint leaves rotation free
            public Collider[] contacts, handles;
            public Vector3 axis, origin, reference;
            public float previous, swept, dwell;
            public int station, pending;
            public bool moving;
            public Vector3 Position => t.position;
            public Quaternion Rotation => t.rotation;
            public bool Ready => ab && ab.dofCount > 0;
            public float Joint => Ready ? ab.jointPosition[0] : 0;          // rad or m
        }
        protected readonly List<PartBody> parts = new();
        Transform frame;

        /// <summary>Difficulty; equipment settings for every physical lab.</summary>
        protected EquipmentSettings Tuning => ctx?.equipment ?? new EquipmentSettings();

        // Hand strength: the most the tracked hand can pull its physics hand with.
        public const float HandForce = 90f, HandTorque = 4f, HandMass = .4f;
        // Release as soon as the grasp is no longer clear: little hysteresis, no grace time.
        public const float ReleaseRatio = .9f;

        protected PartBody Register(Transform t, Mount mount, float mass, Vector3 axis = default)
        {
            var rb = t.gameObject.AddComponent<Rigidbody>();
            rb.mass = mass;
            rb.useGravity = true;
            rb.solverIterations = 20;
            rb.solverVelocityIterations = 10;
            rb.maxDepenetrationVelocity = .85f;
            rb.maxAngularVelocity = 19;
            // Heavier feel with resistance: the bounded hand force moves a damped part more slowly.
            float r = Mathf.Clamp01(Tuning.resistance);
            rb.angularDamping = Mathf.Lerp(.4f, 5f, r);
            rb.linearDamping = Mathf.Lerp(.04f, 6f, r);
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            var contacts = t.GetComponentsInChildren<Collider>();
            var part = new PartBody { rb = rb, t = t, mount = mount, origin = t.position, axis = t.TransformDirection(axis),
                contacts = contacts, handles = contacts,
                reference = axis == Vector3.up ? Vector3.forward : Vector3.up };
            parts.Add(part);
            return part;
        }

        /// <summary>
        /// A revolute (Axle) or prismatic (Rail, Button) link on an immovable frame. Limits are degrees for
        /// an axle and metres for a rail; lower == upper means unlimited rotation.
        /// </summary>
        protected PartBody Joint(Transform t, Mount mount, float mass, Vector3 localAxis, float lower, float upper)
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
            // Resistance is physical: Coulomb friction in the joint plus viscous damping on the link.
            float r = Mathf.Clamp01(Tuning.resistance);
            if (mount == Mount.Button) { ab.jointFriction = .02f; ab.linearDamping = .05f; ab.angularDamping = .05f; }
            else if (mount == Mount.Axle) { ab.jointFriction = Mathf.Lerp(.01f, 1.6f, r); ab.angularDamping = Mathf.Lerp(.05f, 9f, r); ab.linearDamping = .05f; }
            else { ab.jointFriction = Mathf.Lerp(.05f, 18f, r); ab.linearDamping = Mathf.Lerp(.05f, 14f, r); ab.angularDamping = .05f; }
            ab.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            var contacts = t.GetComponentsInChildren<Collider>();
            var part = new PartBody { ab = ab, t = t, mount = mount, origin = t.position, axis = worldAxis,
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
            public Rigidbody body;          // the physics hand
            public ConfigurableJoint joint; // physics hand to part, at the point held
            public Vector3 offset, desired; // tracked grasp point = hand point + offset
            public Quaternion rotation;     // tracked hand rotation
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
                // Drop the joint at once. Re-enable the solid skin only once the fingers
                // have cleared the piece, avoiding a false ejection impulse.
                if (joint) { if (Application.isPlaying) UnityEngine.Object.Destroy(joint); else UnityEngine.Object.DestroyImmediate(joint); }
                joint = null;
                if (force || part != null) Restore(true);
                if (part != null && part.t && rig != null)
                {
                    leaving = part;
                    leavingRig = rig;
                    Restore(force);
                }
                part = null;
                rig = null;
            }
        }
        readonly Hold[] hands = { new(), new() };
        public bool IsHolding => hands[0].part != null || hands[1].part != null;
        public bool Holds(int side) => hands[side].part != null;
        public int Slips { get; private set; }

        /// <summary>
        /// Where the rendered hand belongs while it holds something: the tracked grasp point maps onto the physics
        /// hand. A renderer moves the hand mesh by <c>to + turn * (p - from)</c>.
        /// </summary>
        public bool HandShift(int side, out Vector3 from, out Vector3 to, out Quaternion turn)
        {
            var h = hands[side];
            from = to = default; turn = Quaternion.identity;
            if (h.part == null || !h.body) return false;
            from = h.desired;
            to = h.body.position;
            turn = h.body.rotation * Quaternion.Inverse(h.rotation);
            return true;
        }
        /// <summary>The physics hand's grasp point (tests and telemetry).</summary>
        public Vector3 GraspPoint(int side) => hands[side].body ? hands[side].body.position : default;

        public override void Pause()
        {
            foreach (var hand in hands) hand.Release(true);
            base.Pause();
        }
        public override void End()
        {
            foreach (var hand in hands) { hand.Release(true); hand.body = null; }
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

        Rigidbody HandBody(int i)
        {
            var h = hands[i];
            if (h.body) return h.body;
            var go = new GameObject(i == 0 ? "Physics hand L" : "Physics hand R");
            go.transform.SetParent(root, false);
            var rb = h.body = go.AddComponent<Rigidbody>();
            rb.mass = HandMass;
            rb.useGravity = false;
            rb.linearDamping = 0;
            rb.angularDamping = .5f;
            rb.maxAngularVelocity = 30;
            rb.solverIterations = 20;
            rb.solverVelocityIterations = 10;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            // No colliders: set a hand-sized inertia explicitly.
            rb.centerOfMass = Vector3.zero;
            rb.inertiaTensor = Vector3.one * .0012f;
            rb.inertiaTensorRotation = Quaternion.identity;
            return rb;
        }

        void Sample(int i, HandContactRig rig, float dt)
        {
            var hand = hands[i];
            hand.Restore();
            if (ctx.hands == null || !ctx.hands.TryGetHand((Side)i, out var sample)) { hand.Release(); return; }
            var g = ctx.grab;
            // Raw thresholds: the sandbox has no assisted grab, and lets go the moment the grasp is not clear.
            bool holding = hand.part != null;
            bool grip = g.allowGrip && sample.grip >= g.gripThreshold * (holding && !hand.pinch ? ReleaseRatio : 1);
            bool pinch = g.allowPinch && sample.pinch >= g.pinchThreshold * (holding && hand.pinch ? ReleaseRatio : 1);
            if (holding && !(hand.pinch ? pinch : grip) || holding && !hand.part.t) { hand.Release(); holding = false; }
            hand.rotation = Quaternion.Dot(sample.rotation, sample.rotation) > .5f ? sample.rotation : Quaternion.identity;
            if (!holding && (grip || pinch) && !ctx.handBusy(i))
            {
                // Join at the point actually held. No reach extension or pull to a centre.
                float best = float.MaxValue;
                PartBody chosen = null; bool tips = false; Vector3 at = default, from = default;
                foreach (var p in parts)
                {
                    if (p.grasp == Grasp.None) continue;
                    foreach (bool usePinch in new[] { true, false })
                    {
                        if (usePinch ? !pinch : !grip) continue;
                        if (!Takes(sample, p, usePinch, out var contact)) continue;
                        var point = usePinch ? sample.pinchPoint : sample.palm;
                        float d = (contact - point).sqrMagnitude;
                        if (d >= best) continue;
                        best = d; chosen = p; tips = usePinch; at = contact; from = point;
                    }
                }
                if (chosen != null) Take(i, chosen, tips, at, from, rig);
            }
            if (hand.part != null) hand.desired = (hand.pinch ? sample.pinchPoint : sample.palm) + hand.offset;
            else
            {
                // An idle physics hand just sits on the tracked hand.
                var body = HandBody(i);
                body.position = sample.palm; body.rotation = hand.rotation;
                body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
            }
        }

        void Take(int i, PartBody p, bool pinch, Vector3 contact, Vector3 from, HandContactRig rig)
        {
            var hand = hands[i];
            var body = HandBody(i);
            body.position = contact; body.rotation = hand.rotation;
            body.transform.SetPositionAndRotation(contact, hand.rotation);
            body.linearVelocity = p.rb ? p.rb.linearVelocity : Vector3.zero;
            body.angularVelocity = Vector3.zero;
            var j = body.gameObject.AddComponent<ConfigurableJoint>();
            j.autoConfigureConnectedAnchor = true;
            j.anchor = Vector3.zero;
            if (p.ab) j.connectedArticulationBody = p.ab; else j.connectedBody = p.rb;
            j.xMotion = j.yMotion = j.zMotion = ConfigurableJointMotion.Locked;
            var turn = p.spinHandle ? ConfigurableJointMotion.Free : ConfigurableJointMotion.Locked;
            j.angularXMotion = j.angularYMotion = j.angularZMotion = turn;
            j.enableCollision = false;
            hand.joint = j;
            hand.part = p;
            hand.pinch = pinch;
            hand.offset = contact - from;
            hand.desired = contact;
            hand.rig = rig;
            hand.Restore(true);
            rig?.Ignore(p.contacts, true);
        }

        public void PhysicsStep(float dt, HandContactRig[] rigs = null)
        {
            if (State != "running" || Step == "fit" || dt <= 0) return;
            for (int i = 0; i < 2; i++) Sample(i, rigs?[i], dt);
            for (int i = 0; i < 2; i++)
            {
                var h = hands[i];
                if (h.part == null) continue;
                // A tracked hand far from where its physics hand is held: let go, counted as a slip.
                if (Vector3.Distance(h.desired, h.body.position) > Tuning.SlipDistance)
                {
                    h.Release();
                    Slips++;
                    Misses++;
                    ctx.say("太快了，放慢並握穩", 2);
                    continue;
                }
                Pull(h, dt);
            }
            foreach (var p in parts)
                if (p.t) Observe(p, hands[0].part == p || hands[1].part == p, dt);
        }

        // Bounded PD pull of the physics hand toward the tracked grasp pose.
        void Pull(Hold h, float dt)
        {
            var rb = h.body;
            float rate = 1f / Mathf.Max(dt, 1e-3f);
            var wanted = (h.desired - rb.position) * (.6f * rate);
            var force = Vector3.ClampMagnitude((wanted - rb.linearVelocity) * (rb.mass * rate), HandForce);
            rb.AddForce(force, ForceMode.Force);
            if (h.part.spinHandle) return;
            var q = h.rotation * Quaternion.Inverse(rb.rotation);
            q.ToAngleAxis(out float degrees, out var axis);
            if (Mathf.Abs(degrees) < .01f || !float.IsFinite(axis.x)) return;
            var spin = axis * (Mathf.DeltaAngle(0, degrees) * Mathf.Deg2Rad * .6f * rate);
            var torque = Vector3.ClampMagnitude(rb.inertiaTensorRotation * Vector3.Scale(rb.inertiaTensor,
                Quaternion.Inverse(rb.inertiaTensorRotation) * (spin - rb.angularVelocity)) * rate, HandTorque);
            rb.AddTorque(torque, ForceMode.Force);
        }

        public override bool MoveItem(int id, float x, float z)
        {
            foreach (var h in hands) h.Release(true);
            return base.MoveItem(id, x, z);
        }

        /// <summary>Moves the whole device (root) to a table-local spot, carrying loose parts and the jointed frame.</summary>
        protected void Relocate(Vector3 local)
        {
            if (!root) return;
            foreach (var h in hands) h.Release(true);
            var before = root.position;
            root.localPosition = new Vector3(local.x, root.localPosition.y, local.z);
            var delta = root.position - before;
            foreach (var p in parts)
                if (p.rb) { p.rb.position += delta; p.rb.transform.position = p.rb.position; p.rb.linearVelocity = Vector3.zero; p.origin += delta; }
                else p.origin += delta;
            if (frame && frame.TryGetComponent<ArticulationBody>(out var ab)) ab.TeleportRoot(frame.position, frame.rotation);
        }

        /// <summary>Rotation about the joint axis from the frame's reference direction (deg).</summary>
        protected float Angle(PartBody part, float dt) =>
            Vector3.SignedAngle(root.TransformDirection(part.reference), part.Rotation * part.reference, part.axis);

        protected float Along(PartBody part, float dt, float previous) => Vector3.Dot(part.Position - part.origin, part.axis);

        /// <summary>Kept for subclasses; the physics hand now carries wrist roll through its joint.</summary>
        protected bool UsesRoll;
    }
}
