using Formosa.MR.HandTracking;
using UnityEngine;

namespace Formosa.MR.HandPhysics
{
    // Kinematic bones move in physics time. Three capsules per finger, four
    // overlapping palm rays and a transverse wrist span both faces and edges.
    public sealed class HandContactRig
    {
        readonly Rigidbody[] bodies = new Rigidbody[20];
        readonly CapsuleCollider[] skin = new CapsuleCollider[20];
        readonly Transform root;

        public HandContactRig(Transform parent,Side side)
        {
            root=new GameObject(side+"HandContacts").transform;
            root.SetParent(parent,false);
            for(int i=0;i<bodies.Length;i++)
            {
                var go=new GameObject(i<15 ? "Finger"+(i/3)+"_"+(i%3) : i==19 ? "Wrist" : "Palm"+(i-15));
                go.transform.SetParent(root,false);
                var col=skin[i]=go.AddComponent<CapsuleCollider>();
                col.radius=i<3 ? .012f : i<15 ? .009f : .016f;
                col.height=col.radius*2;
                col.contactOffset=.0015f;
                var body=bodies[i]=go.AddComponent<Rigidbody>();
                body.isKinematic=true;
                body.useGravity=false;
                body.collisionDetectionMode=CollisionDetectionMode.ContinuousSpeculative;
                col.enabled=false;
            }
        }

        public void Disable()
        {
            foreach(var col in skin) if(col.enabled) col.enabled=false;
        }

        public bool Intersects(Collider[] parts)
        {
            foreach(var col in skin)
            {
                if(!col.enabled) continue;
                foreach(var part in parts)
                {
                    if(!part || !part.enabled || !col.bounds.Intersects(part.bounds)) continue;
                    if(Physics.ComputePenetration(col,col.transform.position,col.transform.rotation,
                        part,part.transform.position,part.transform.rotation,out _,out _)) return true;
                }
            }
            return false;
        }

        public void Ignore(Rigidbody rb,bool ignore)=>Ignore(rb.GetComponentsInChildren<Collider>(),ignore);

        public void Ignore(Collider[] parts,bool ignore)
        {
            foreach(var c in parts)
                if(c) foreach(var col in skin) Physics.IgnoreCollision(col,c,ignore);
        }

        public void Move(HandSample h,float dt)
        {
            Vector3 across=h.index.tracked && h.little.tracked ? h.index.root-h.little.root : Vector3.right*.06f;
            Vector3 forward=(h.indexTip-h.palm).normalized;
            Vector3 wrist=Vector3.Distance(h.wrist,h.palm) is >.01f and <.14f ? h.wrist : h.palm-forward*.045f;
            Segment(19,wrist-across*.31f,wrist+across*.31f,dt);
            for(int i=0;i<5;i++)
            {
                var f=h.Finger(i);
                float lateral=(2.5f-i)/3;
                if(i>0)
                {
                    var knuckle=f.tracked ? f.root : h.palm+across*lateral+forward*.034f;
                    Segment(14+i,wrist+across*(lateral*.65f),knuckle,dt);
                }
                if(!f.tracked)
                {
                    if(i==1 && Vector3.Distance(h.indexTip,h.palm) is >.01f and <.19f)
                        Segment(3,h.palm,h.indexTip,dt);
                    else skin[i*3].enabled=false;
                    skin[i*3+1].enabled=skin[i*3+2].enabled=false;
                    continue;
                }
                Segment(i*3,f.root,f.middle,dt);
                Segment(i*3+1,f.middle,f.distal,dt);
                Segment(i*3+2,f.distal,f.tip,dt);
            }
        }

        void Segment(int i,Vector3 a,Vector3 b,float dt)
        {
            var col=skin[i];
            var body=bodies[i];
            var axis=b-a;
            float length=axis.magnitude;
            if(length>.155f) { col.enabled=false; return; }
            var target=(a+b)*.5f;
            var rotation=length>.0001f ? Quaternion.FromToRotation(Vector3.up,axis) : Quaternion.identity;
            float height=length+col.radius*2;
            if(Mathf.Abs(col.height-height)>.001f) col.height=height;
            if(!col.enabled || Vector3.Distance(body.position,target)>.23f)
            {
                // Re-acquisition must not sweep through the table from the old pose.
                body.position=target; body.rotation=rotation;
                col.enabled=true;
                return;
            }
            body.MovePosition(Vector3.MoveTowards(body.position,target,Mathf.Min(.036f,dt*2.4f)));
            body.MoveRotation(rotation);
        }
    }
}
