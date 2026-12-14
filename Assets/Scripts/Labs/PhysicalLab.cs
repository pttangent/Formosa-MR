using System.Collections.Generic;
using Formosa.MR.HandPhysics;
using Formosa.MR.HandTracking;
using UnityEngine;

namespace Formosa.MR.Labs
{
    public abstract class PhysicalLab : Lab
    {
        protected enum Mount { Loose, Axle, Rail, Button }
        protected sealed class PartBody
        {
            public Rigidbody rb;
            public Mount mount;
            public Collider[] contacts;
            public Vector3 axis, origin, reference;
            public float previous, swept;
            public int station;
            public bool moving;
        }
        protected readonly List<PartBody> parts=new();

        protected PartBody Register(Transform t,Mount mount,float mass,Vector3 axis=default)
        {
            var rb=t.gameObject.AddComponent<Rigidbody>();
            rb.mass=mass;
            rb.useGravity=mount==Mount.Loose;
            rb.solverIterations=16;
            rb.solverVelocityIterations=8;
            rb.maxDepenetrationVelocity=.85f;
            rb.maxAngularVelocity=19;
            rb.angularDamping=mount==Mount.Axle?1.6f:.4f;
            rb.linearDamping=mount==Mount.Rail?5f:.04f;
            rb.interpolation=RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode=mount==Mount.Loose?CollisionDetectionMode.ContinuousDynamic:CollisionDetectionMode.ContinuousSpeculative;
            var part=new PartBody{rb=rb,mount=mount,origin=t.position,axis=t.TransformDirection(axis),
                contacts=t.GetComponentsInChildren<Collider>(),reference=axis==Vector3.up?Vector3.forward:Vector3.up};
            parts.Add(part);
            return part;
        }
        protected abstract void Observe(PartBody part,bool held,float dt);

        sealed class Hold
        {
            public PartBody part;
            public HandContactRig rig;
            public bool pinch;
            public Vector3 at, offset, desired;
            public Quaternion relative, rotation;
            PartBody leaving;
            HandContactRig leavingRig;
            public void Restore(bool force=false)
            {
                if(leaving==null) return;
                if(leaving.rb)
                {
                    if(!force && leavingRig.Intersects(leaving.contacts)) return;
                    leavingRig.Ignore(leaving.rb,false);
                }
                leaving=null;
                leavingRig=null;
            }
            public void Release(bool force=false)
            {
                // Immediately stop applying force. Re-enable solid skin only once the
                // fingers have cleared the piece, avoiding a false ejection impulse.
                if(force || part!=null) Restore(true);
                if(part!=null && part.rb && rig!=null)
                {
                    leaving=part;
                    leavingRig=rig;
                    Restore(force);
                }
                part=null;
                rig=null;
            }
        }
        readonly Hold[] hands={new(),new()};
        public bool IsHolding=>hands[0].part!=null || hands[1].part!=null;
        public override void Pause()
        {
            foreach(var hand in hands) hand.Release(true);
            base.Pause();
        }
        public override void End()
        {
            foreach(var hand in hands) hand.Release(true);
            if(root) root.gameObject.SetActive(false);
            base.End();
        }

        void Sample(int i,HandContactRig rig)
        {
            var hand=hands[i];
            hand.Restore();
            if(ctx.hands==null || !ctx.hands.TryGetHand((Side)i,out var sample))
            {hand.Release();return;}
            var g=ctx.grab;
            bool grip=g.allowGrip && sample.grip>=g.EffectiveGrip*(hand.part!=null && !hand.pinch?g.releaseRatio:1);
            bool pinch=g.allowPinch && sample.pinch>=g.EffectivePinch*(hand.part!=null && hand.pinch?g.releaseRatio:1);
            if(hand.part!=null && !(hand.pinch?pinch:grip)) hand.Release();
            if(!grip && !pinch) return;
            var rotation=Quaternion.Dot(sample.rotation,sample.rotation)>.5f?sample.rotation:Quaternion.identity;
            if(hand.part==null)
            {
                // Capture the point actually touched. No reach extension or teleport to a centre.
                float best=float.MaxValue;
                void Try(Vector3 point,bool tips)
                {
                    float radius=tips ? .012f : .023f;
                    foreach(var p in parts)
                    {
                        if(p.mount==Mount.Button) continue;
                        foreach(var col in p.contacts)
                        {
                            if(!col || !col.enabled || col is MeshCollider) continue;
                            var contact=col.ClosestPoint(point);
                            float distance=(contact-point).sqrMagnitude;
                            if(distance>radius*radius || distance>=best) continue;
                            best=distance;
                            hand.part=p;
                            hand.pinch=tips;
                            hand.at=Quaternion.Inverse(p.rb.rotation)*(contact-p.rb.position);
                            hand.offset=contact-point;
                        }
                    }
                }
                if(grip) Try(sample.palm,false);
                if(pinch) Try(sample.pinchPoint,true);
                if(hand.part==null) return;
                hand.Restore(true);
                hand.relative=Quaternion.Inverse(rotation)*hand.part.rb.rotation;
                hand.rig=rig;
                rig?.Ignore(hand.part.rb,true);
            }
            hand.desired=(hand.pinch?sample.pinchPoint:sample.palm)+hand.offset;
            hand.rotation=rotation*hand.relative;
            var rb=hand.part.rb;
            if(Vector3.Distance(hand.desired,rb.position+rb.rotation*hand.at)>.145f) hand.Release();
        }

        public void PhysicsStep(float dt,HandContactRig[] rigs=null)
        {
            if(State!="running" || Step=="fit" || dt<=0) return;
            for(int i=0;i<2;i++) Sample(i,rigs?[i]);
            foreach(var p in parts)
            {
                var a=hands[0].part==p?hands[0]:null;
                var b=hands[1].part==p?hands[1]:null;
                Observe(p,a!=null || b!=null,dt);
                if(a==null && b==null) continue;
                if(a==null){a=b;b=null;}
                var rb=p.rb;
                float rate=Mathf.Min(80,.90f/dt);
                var delta=a.desired-rb.position-rb.rotation*a.at;
                if(p.mount==Mount.Rail)
                {
                    float speed=Mathf.Clamp(Vector3.Dot(delta,p.axis)*rate,-3,3);
                    rb.AddForce(p.axis*(speed-Vector3.Dot(rb.linearVelocity,p.axis)),ForceMode.VelocityChange);
                }
                else if(p.mount==Mount.Axle)
                {
                    float error=Twist(p,a);
                    if(b!=null) error=(error+Twist(p,b))*.5f;
                    float speed=Mathf.Clamp(error*Mathf.Deg2Rad*rate,-17,17);
                    rb.AddTorque(p.axis*(speed-Vector3.Dot(rb.angularVelocity,p.axis)),ForceMode.VelocityChange);
                }
                else
                {
                    Quaternion target=a.rotation;
                    Vector3 anchor=a.at, aim=a.desired;
                    if(b!=null)
                    {
                        var span=b.at-a.at;
                        if(span.magnitude>.025f && (b.desired-a.desired).magnitude>.025f)
                            target=Quaternion.FromToRotation(rb.rotation*span,b.desired-a.desired)*rb.rotation;
                        aim=(aim+b.desired)*.5f;
                        anchor=(anchor+b.at)*.5f;
                    }
                    var q=target*Quaternion.Inverse(rb.rotation);
                    q.ToAngleAxis(out float degrees,out var axis);
                    var spin=Mathf.Abs(degrees)<.001f || !float.IsFinite(axis.x)?Vector3.zero:
                        Vector3.ClampMagnitude(axis*(Mathf.DeltaAngle(0,degrees)*Mathf.Deg2Rad*rate),16);
                    var goal=aim-target*anchor;
                    var velocity=Vector3.ClampMagnitude((goal-rb.position)*rate,2.8f);
                    rb.AddForce(velocity-rb.linearVelocity-Physics.gravity*dt,ForceMode.VelocityChange);
                    rb.AddTorque(spin-rb.angularVelocity,ForceMode.VelocityChange);
                }
            }
        }

        float Twist(PartBody p,Hold hand)
        {
            var rb=p.rb;
            if(Step=="turn")
            {
                // Swing-twist decomposition retains wrist roll even when the palm faces the shaft.
                var q=hand.rotation*Quaternion.Inverse(rb.rotation);
                float s=Vector3.Dot(new Vector3(q.x,q.y,q.z),p.axis);
                return Mathf.DeltaAngle(0,2*Mathf.Atan2(s,q.w)*Mathf.Rad2Deg);
            }
            var from=Vector3.ProjectOnPlane(rb.rotation*hand.at,p.axis);
            var to=Vector3.ProjectOnPlane(hand.desired-rb.position,p.axis);
            return Vector3.SignedAngle(from,to,p.axis);
        }
    }
}
