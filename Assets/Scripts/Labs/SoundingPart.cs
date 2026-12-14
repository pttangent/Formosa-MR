using UnityEngine;
using Formosa.MR.HandTracking;
using Sound = Formosa.MR.Labs.SurfaceAudio.Sound;

namespace Formosa.MR.Labs
{
    // Rigid contacts use PhysX. Scripted parts and optical gloves have no solver
    // contacts, so measure motion in the object's own frame instead.
    public sealed class SoundingPart : MonoBehaviour
    {
        public PrimitiveType shape;
        public Sound material;
        public bool sliding, mechanism;
        // Compound bodies have a unit-scale pivot. Their surface is described by
        // the actual colliders, so a pivot-sized proximity probe would cover the table.
        public bool contactOnly;
        Vector3 lastPosition;
        Quaternion lastRotation;
        bool moved;
        float nextHit;
        struct Probe { public bool valid, touching; public Vector3 local; }
        readonly Probe[] probes = new Probe[4];
        Rigidbody body;

        public static SoundingPart Attach(GameObject go, PrimitiveType type, Sound tone)
        {
            var part=go.AddComponent<SoundingPart>();
            part.shape=type;
            part.material=tone;
            return part;
        }

        void Start() => body=GetComponent<Rigidbody>();
        void OnDisable()
        {
            moved=false;
            System.Array.Clear(probes,0,probes.Length);
        }

        void OnCollisionEnter(Collision c)
        {
            if (!SurfaceAudio.Instance || c.contactCount==0) return;
            if (c.rigidbody && c.rigidbody.TryGetComponent<SoundingPart>(out var other) &&
                !c.rigidbody.isKinematic && other.GetInstanceID()<GetInstanceID()) return;
            var hit=c.GetContact(0);
            float speed=Mathf.Abs(Vector3.Dot(c.relativeVelocity,hit.normal));
            if(speed>.045f) Hit(hit.point,speed,material);
        }

        void Hit(Vector3 point,float speed,Sound sound)
        {
            if(Time.unscaledTime<nextHit) return;
            nextHit=Time.unscaledTime+.065f;
            float size=transform.lossyScale.x;
            SurfaceAudio.Instance.Strike(sound,point,speed,Mathf.Clamp(Mathf.Sqrt(.06f/size),.7f,1.4f));
        }

        void OnCollisionStay(Collision c)
        {
            if(!body || body.isKinematic || !SurfaceAudio.Instance || c.contactCount==0) return;
            var hit=c.GetContact(0);
            Vector3 point=hit.point;
            Vector3 surface=c.rigidbody ? c.rigidbody.GetPointVelocity(point) : Vector3.zero;
            float slip=Vector3.ProjectOnPlane(body.GetPointVelocity(point)-surface,hit.normal).magnitude;
            float travel=Vector3.ProjectOnPlane(body.linearVelocity-surface,hit.normal).magnitude;
            bool roll=shape!=PrimitiveType.Cube && travel>.012f && slip<travel*.55f;
            SurfaceAudio.Instance.Motion(this,roll ? Sound.Roll : Sound.Slide,point,roll ? travel : slip);
        }

        public static Vector3 Nearest(PrimitiveType shape,Vector3 p,Vector3 half)
        {
            if(shape==PrimitiveType.Sphere) return Vector3.ClampMagnitude(p,half.x);
            if(shape==PrimitiveType.Cylinder)
            {
                var radial=Vector3.ClampMagnitude(new Vector3(p.x,0,p.z),half.x);
                radial.y=Mathf.Clamp(p.y,-half.y,half.y);
                return radial;
            }
            return Vector3.Min(half,Vector3.Max(-half,p));
        }

        void LateUpdate()
        {
            var audio=SurfaceAudio.Instance;
            float dt=Time.deltaTime;
            if(!audio || dt<=0) return;
            var t=transform;
            if (sliding || mechanism)
            {
                float speed=Vector3.Distance(lastPosition,t.position)/dt+
                    Quaternion.Angle(lastRotation,t.rotation)*Mathf.Deg2Rad*.03f/dt;
                if (moved && speed<1.8f)
                    audio.Motion(this,sliding ? Sound.Slide : Sound.Mechanism,t.position,speed);
                lastPosition=t.position; lastRotation=t.rotation; moved=true;
            }
            if(contactOnly) return;
            for(int i=0;i<2;i++)
            {
                if(!audio.Hand(i,out var hand))
                {
                    probes[2*i]=probes[2*i+1]=default;
                    continue;
                }
                ProbeAt(ref probes[2*i],hand.indexTip,.009f,dt);
                ProbeAt(ref probes[2*i+1],hand.palm,.026f,dt);
            }
        }

        void ProbeAt(ref Probe probe,Vector3 point,float radius,float dt)
        {
            var t=transform;
            var local=Quaternion.Inverse(t.rotation)*(point-t.position);
            var half=t.lossyScale*.5f;
            if(shape==PrimitiveType.Cylinder) half.y*=2;
            var offset=local-Nearest(shape,local,half);
            bool touching=offset.magnitude<radius+(probe.touching ? .004f : 0);
            if (touching && probe.valid)
            {
                var velocity=(local-probe.local)/dt;
                if (velocity.magnitude<4)
                {
                    var n=offset.sqrMagnitude>1e-8f ? offset.normalized : local.normalized;
                    float speed=Mathf.Abs(Vector3.Dot(velocity,n));
                    if (!probe.touching) Hit(point,Mathf.Max(.13f,speed),speed>.48f ? material : Sound.Touch);
                    float rub=Vector3.ProjectOnPlane(velocity,n).magnitude;
                    if (probe.touching && rub>.024f) SurfaceAudio.Instance.Motion(this,Sound.Fabric,point,rub);
                }
            }
            probe=new Probe{valid=true,touching=touching,local=local};
        }
    }
}
