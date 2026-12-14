using Formosa.MR.HandTracking;
using UnityEngine;

namespace Formosa.MR.Labs
{
    public sealed partial class EquipmentLab
    {
        static CapsuleCollider Capsule(Transform parent,Vector3 centre,Vector3 axis,float radius,float length)
        {
            var c=parent.gameObject.AddComponent<CapsuleCollider>();
            c.center=centre;
            c.direction=axis==X?0:axis==Y?1:2;
            c.radius=radius;
            c.height=length;
            c.contactOffset=.001f;
            return c;
        }
        static BoxCollider Block(Transform t,Vector3 centre,Vector3 size)
        {
            var c=t.gameObject.AddComponent<BoxCollider>();
            c.center=centre; c.size=size; c.contactOffset=.001f;
            return c;
        }
        static CapsuleCollider Sleeve(Transform grip,Vector3 axis,float length)
        {
            return Capsule(grip,Vector3.zero,axis,.017f,length+.006f);
        }

        float Scale=>root.lossyScale.x;

        void Assemble()
        {
            var s=Tuning;
            // Static rack and peg geometry. Moving handles and rings have separate bodies.
            if(Step is "ladder" or "tower")
            {
                foreach(var child in root.GetComponentsInChildren<MeshFilter>())
                    if(child.transform.parent==root && child.name=="Cube")
                        Block(child.transform,Vector3.zero,Vector3.one);
            }
            switch(Step)
            {
                case "ladder":
                {
                    Capsule(pivots[0],Vector3.zero,X,.0095f,.38f);
                    foreach(var grip in grips) Sleeve(grip,X,.102f);
                    // A loose bar: nothing guides it onto a rung. It is lifted with a closed hand only.
                    var bar=Register(pivots[0],Mount.Loose,.34f);
                    bar.station=1; bar.grasp=Grasp.Grip;
                    SoundingPart.Attach(pivots[0].gameObject,PrimitiveType.Cylinder,SurfaceAudio.Sound.Metal).contactOnly=true;
                    break;
                }
                case "tower":
                {
                    float rise=s.towerRise, half=s.towerSpan*.5f;
                    for(int i=0;i<2;i++)
                    {
                        float x=i==0?-half:half, up=i==1?rise:0;
                        Capsule(root,new Vector3(x,.109f+up,0),Y,.0125f,.16f);
                        // The broad, low foot is separate from the narrow spindle.
                        var disk=Pivot(root,"Foot",new Vector3(x,.037f+up,0));
                        for(int j=0;j<6;j++)
                        {
                            var strip=Pivot(disk,"Support",Vector3.zero);
                            strip.localRotation=Quaternion.AngleAxis(j*30,Y);
                            Block(strip,Vector3.zero,Mm(117,14,31));
                        }
                    }
                    float d=RingDiameter*.001f;
                    for(int i=0;i<rings.Length;i++)
                    {
                        var ring=Pivot(root,"Ring "+i,rings[i].localPosition);
                        rings[i].SetParent(ring,true);
                        const int n=16;
                        for(int j=0;j<n;j++)
                        {
                            var segment=Pivot(ring,"Rim",Vector3.zero);
                            segment.localRotation=Quaternion.AngleAxis((j+.5f)*360/n,Y);
                            Capsule(segment,X*(.375f*d*Mathf.Cos(Mathf.PI/n)),Z,.125f*d,.25f*d+.75f*d*Mathf.Sin(Mathf.PI/n));
                        }
                        var body=Register(ring,Mount.Loose,.075f);
                        body.station=i==1?2:1; body.grasp=Grasp.Any;
                        SoundingPart.Attach(ring.gameObject,PrimitiveType.Cylinder,SurfaceAudio.Sound.Polymer).contactOnly=true;
                    }
                    break;
                }
                case "bike":
                {
                    // One through-shaft on a revolute joint. Either crank turns the other; neither can come off.
                    var shaft=Pivot(root,"Through shaft",Mm(0,161,0));
                    var handles=new Collider[2];
                    for(int i=0;i<2;i++)
                    {
                        pivots[i].SetParent(shaft,true);
                        Block(pivots[i],Mm(0,0,36),Mm(17,30,101));
                        handles[i]=Sleeve(grips[i],X,.086f);
                    }
                    var crank=Joint(shaft,Mount.Axle,.52f,X,0,0);
                    crank.handles=handles; crank.spinHandle=true;
                    break;
                }
                case "wheel":
                {
                    var handle=Sleeve(grips[0],Y,.086f);
                    Block(pivots[0],new Vector3(0,0,ArmCentre),Mm(36,16,ArmLength));
                    var wheel=Joint(pivots[0],Mount.Axle,.32f,Y,0,0);
                    wheel.handles=new Collider[]{handle}; wheel.spinHandle=true;
                    break;
                }
                case "turn":
                {
                    UsesRoll=true;
                    float limit=Mathf.Min(100,s.turnArc*.5f+15);
                    for(int i=0;i<2;i++)
                    {
                        var handle=Sleeve(grips[i],Y,.098f);
                        for(int k=-1;k<=1;k+=2) Capsule(pivots[i],Mm(0,52*k,-28),Z,.0095f,.065f);
                        Joint(pivots[i],Mount.Axle,.18f,Z,-limit,limit).handles=new Collider[]{handle};
                    }
                    break;
                }
                case "box":
                {
                    float half=s.boxStroke*.5f*Scale;
                    for(int i=0;i<2;i++)
                    {
                        var sled=grips[i].parent;
                        var handle=Sleeve(grips[i],X,.086f);
                        Block(sled,Mm(0,29,0),Mm(137,32,78));
                        for(int k=-1;k<=1;k+=2) Block(sled,Mm(k*53,65,0),Mm(17,68,32));
                        // Carriage centred on its rail; the joint origin is the rail centre.
                        sled.localPosition=Vector3.zero;
                        var part=Joint(sled,Mount.Rail,.4f,Z,-half,half);
                        part.handles=new Collider[]{handle}; part.spinHandle=true;
                        part.station=0;
                    }
                    break;
                }
                case "stand":
                {
                    float depth=s.pressDepth*Scale;
                    foreach(var pad in pads)
                    {
                        var carrier=Pivot(root,"Spring pad",pad.localPosition);
                        pad.SetParent(carrier,true);
                        for(int j=0;j<6;j++)
                        {
                            var strip=Pivot(carrier,"Cap",Vector3.zero);
                            strip.localRotation=Quaternion.AngleAxis(j*30,Y);
                            Block(strip,Vector3.zero,Mm(79,10,21));
                        }
                        Joint(carrier,Mount.Button,.045f,Y,-depth,0);
                        SoundingPart.Attach(carrier.gameObject,PrimitiveType.Cylinder,SurfaceAudio.Sound.Polymer).contactOnly=true;
                    }
                    break;
                }
            }
        }

        // A candidate state must hold still for the set time before it counts. Never moves the part.
        bool Settle(PartBody p,int candidate,float dt)
        {
            if(candidate==0 || candidate==p.station){p.pending=0;p.dwell=0;return false;}
            if(candidate!=p.pending){p.pending=candidate;p.dwell=0;}
            p.dwell+=dt;
            if(p.dwell+1e-4f<Tuning.hold) return false;
            p.station=candidate; p.pending=0; p.dwell=0;
            return true;
        }

        // Read actual motion only. No target state is ever fed back into a part.
        protected override void Observe(PartBody p,bool held,float dt)
        {
            var s=Tuning;
            var local=root.InverseTransformPoint(p.Position);
            switch(p.mount)
            {
                case Mount.Axle:
                {
                    float now=Angle(p,dt);
                    float delta=Mathf.DeltaAngle(p.previous,now);
                    p.previous=now;
                    if(Step=="turn")
                    {
                        float half=s.turnArc*.5f;
                        int side=now>=half-1?1:now<=-half+1?-1:0;
                        int before=p.station;
                        if(Settle(p,side,dt) && before!=0) RecordMotion(p.Position);
                        break;
                    }
                    // One full turn in either direction is one repetition.
                    p.swept+=delta;
                    if(Mathf.Abs(p.swept)>=360){RecordMotion(p.Position);p.swept=0;}
                    break;
                }
                case Mount.Rail:
                {
                    float along=Along(p,dt,p.swept);
                    p.swept=along;
                    float end=s.boxStroke*.5f*Scale-.008f;
                    int candidate=along>=end?1:along<=-end?-1:0;
                    int before=p.station;
                    if(Settle(p,candidate,dt) && before!=0) RecordMotion(p.Position);
                    break;
                }
                case Mount.Button:
                {
                    float down=-p.Joint;
                    float depth=s.pressDepth*Scale;
                    if(down<depth*.3f){p.moving=false;p.dwell=0;break;}
                    if(p.moving || down<depth*.8f) break;
                    p.dwell+=dt;
                    if(p.dwell+1e-4f>=s.hold){p.moving=true;p.dwell=0;RecordMotion(p.Position);}
                    break;
                }
                case Mount.Loose:
                {
                    var rb=p.rb;
                    if(held || rb.linearVelocity.magnitude>.045f || rb.angularVelocity.magnitude>.65f)
                    {p.pending=0;p.dwell=0;break;}
                    int station=0;
                    if(Step=="tower")
                    {
                        float half=s.towerSpan*.5f, play=Mathf.Max(.004f,(s.ringHole-.024f)*.5f+.003f);
                        float top=.18f+(local.x>0?s.towerRise:0);
                        if(local.y<top && Mathf.Abs(Mathf.Abs(local.x)-half)<play && Mathf.Abs(local.z)<play)
                            station=local.x<0?1:2;
                    }
                    else
                    {
                        float rest=s.firstRung+.018f;
                        int rung=Mathf.RoundToInt((local.y-rest)/s.rungSpacing);
                        // Both ends level on one rung pair; a tilted or half-placed bar is not counted.
                        if(rung>=0 && rung<s.rungs && Mathf.Abs(local.y-rest-rung*s.rungSpacing)<.009f &&
                           Mathf.Abs(local.x)<.033f && Mathf.Abs(local.z+.032f)<.033f &&
                           Mathf.Abs(Vector3.Dot(rb.rotation*X,root.right))>.995f) station=rung+1;
                    }
                    if(Settle(p,station,dt)) RecordMotion(p.Position);
                    break;
                }
            }
        }
    }
}
