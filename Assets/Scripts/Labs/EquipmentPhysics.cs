using System.Collections.Generic;
using Formosa.MR.HandPhysics;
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
        static void Sleeve(Transform grip,Vector3 axis,float length)
        {
            Capsule(grip,Vector3.zero,axis,.017f,length+.006f);
        }

        PartBody Body(Transform t,Mount mount,float mass,Vector3 axis=default)
        {
            var part=Register(t,mount,mass,axis);
            if(mount==Mount.Axle)
            {
                var bearing=t.gameObject.AddComponent<HingeJoint>();
                bearing.axis=axis;
                bearing.anchor=Vector3.zero;
                bearing.autoConfigureConnectedAnchor=false;
                bearing.connectedAnchor=t.position;
                if(Step=="turn")
                {
                    bearing.limits=new JointLimits{min=-105,max=105};
                    bearing.useLimits=true;
                }
                part.previous=Angle(part);
            }
            if(mount is Mount.Rail or Mount.Button)
            {
                bool button=mount==Mount.Button;
                float half=(button ? .003f : .09f)*root.lossyScale.x;
                var joint=t.gameObject.AddComponent<ConfigurableJoint>();
                joint.axis=axis;
                joint.secondaryAxis=X;
                joint.autoConfigureConnectedAnchor=false;
                joint.connectedAnchor=button?t.position-part.axis*half:t.parent.position;
                joint.xMotion=ConfigurableJointMotion.Limited;
                joint.yMotion=joint.zMotion=ConfigurableJointMotion.Locked;
                joint.angularXMotion=joint.angularYMotion=joint.angularZMotion=ConfigurableJointMotion.Locked;
                joint.linearLimit=new SoftJointLimit{limit=half,contactDistance=.0005f};
                part.origin=joint.connectedAnchor;
                if(button)
                {
                    joint.xDrive=new JointDrive{positionSpring=140,positionDamper=3.6f,maximumForce=6};
                    joint.targetPosition=-X*half;
                }
            }
            return part;
        }

        void Assemble()
        {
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
                    Capsule(pivots[0],Vector3.zero,X,.0095f,.38f);
                    foreach(var grip in grips) Sleeve(grip,X,.102f);
                    Body(pivots[0],Mount.Loose,.34f).station=1;
                    SoundingPart.Attach(pivots[0].gameObject,PrimitiveType.Cylinder,SurfaceAudio.Sound.Metal).contactOnly=true;
                    break;
                case "tower":
                    for(int i=0;i<2;i++)
                    {
                        float x=i==0?-.1f:.1f;
                        Capsule(root,new Vector3(x,.109f,0),Y,.0125f,.16f);
                        // The broad, low foot is separate from the narrow spindle.
                        var disk=Pivot(root,"Foot",new Vector3(x,.037f,0));
                        for(int j=0;j<6;j++)
                        {
                            var strip=Pivot(disk,"Support",Vector3.zero);
                            strip.localRotation=Quaternion.AngleAxis(j*30,Y);
                            Block(strip,Vector3.zero,Mm(117,14,31));
                        }
                    }
                    for(int i=0;i<rings.Length;i++)
                    {
                        var ring=Pivot(root,"Ring "+i,rings[i].localPosition);
                        rings[i].SetParent(ring,true);
                        const int n=16;
                        for(int j=0;j<n;j++)
                        {
                            var segment=Pivot(ring,"Rim",Vector3.zero);
                            segment.localRotation=Quaternion.AngleAxis((j+.5f)*360/n,Y);
                            Capsule(segment,X*(.0375f*Mathf.Cos(Mathf.PI/n)),Z,.0125f,.025f+.075f*Mathf.Sin(Mathf.PI/n));
                        }
                        Body(ring,Mount.Loose,.075f).station=i==1?2:1;
                        SoundingPart.Attach(ring.gameObject,PrimitiveType.Cylinder,SurfaceAudio.Sound.Polymer).contactOnly=true;
                    }
                    break;
                case "bike":
                    // One through-shaft. Either crank can transmit torque to the other.
                    var shaft=Pivot(root,"Through shaft",Mm(0,161,0));
                    for(int i=0;i<2;i++)
                    {
                        pivots[i].SetParent(shaft,true);
                        Block(pivots[i],Mm(0,0,36),Mm(17,30,101));
                        Sleeve(grips[i],X,.086f);
                    }
                    Body(shaft,Mount.Axle,.52f,X);
                    break;
                case "wheel":
                    Sleeve(grips[0],Y,.086f);
                    Block(pivots[0],Mm(0,0,-30),Mm(36,16,170));
                    Body(pivots[0],Mount.Axle,.32f,Y);
                    break;
                case "turn":
                    for(int i=0;i<2;i++)
                    {
                        Sleeve(grips[i],Y,.098f);
                        for(int s=-1;s<=1;s+=2) Capsule(pivots[i],Mm(0,52*s,-28),Z,.0095f,.065f);
                        Body(pivots[i],Mount.Axle,.18f,Z);
                    }
                    break;
                case "box":
                    for(int i=0;i<2;i++)
                    {
                        var sled=grips[i].parent;
                        Sleeve(grips[i],X,.086f);
                        Block(sled,Mm(0,29,0),Mm(137,32,78));
                        for(int s=-1;s<=1;s+=2) Block(sled,Mm(s*53,65,0),Mm(17,68,32));
                        Body(sled,Mount.Rail,.4f,Z).station=i==0?-1:1;
                    }
                    break;
                case "stand":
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
                        Body(carrier,Mount.Button,.045f,Y);
                        SoundingPart.Attach(carrier.gameObject,PrimitiveType.Cylinder,SurfaceAudio.Sound.Polymer).contactOnly=true;
                    }
                    break;
            }
        }

        float Angle(PartBody part)=>Vector3.SignedAngle(root.TransformDirection(part.reference),
            part.rb.rotation*part.reference,part.axis);

        // Read actual motion only. No target state is ever fed back into a joint.
        protected override void Observe(PartBody p,bool held,float dt)
        {
            var rb=p.rb;
            var local=root.InverseTransformPoint(rb.position);
            float along=Vector3.Dot(rb.position-p.origin,p.axis)/root.lossyScale.x;
            switch(p.mount)
            {
                case Mount.Axle:
                    float now=Angle(p);
                    p.swept+=Mathf.DeltaAngle(p.previous,now);
                    p.previous=now;
                    if(Mathf.Abs(p.swept)>=(Step=="turn"?45:360))
                    {
                        RecordMotion(rb.position);
                        p.swept=0;
                    }
                    break;
                case Mount.Rail:
                    if(Mathf.Abs(along)>.082f && p.station*along<0)
                    {
                        p.station=-p.station;
                        RecordMotion(rb.position);
                    }
                    break;
                case Mount.Button:
                    if(along>.001f) p.moving=false;
                    if(along<-.001f && !p.moving){p.moving=true;RecordMotion(rb.position);}
                    break;
                case Mount.Loose:
                    if(held || rb.linearVelocity.magnitude>.045f || rb.angularVelocity.magnitude>.65f) return;
                    int station=0;
                    if(Step=="tower")
                    {
                        if(local.y<.18f && Mathf.Abs(Mathf.Abs(local.x)-.10f)<.017f && Mathf.Abs(local.z)<.017f)
                            station=local.x<0?1:2;
                    }
                    else
                    {
                        int rung=Mathf.RoundToInt((local.y-.094f)/.065f);
                        if(rung>=0 && rung<=4 && Mathf.Abs(local.y-.094f-rung*.065f)<.009f &&
                           Mathf.Abs(local.x)<.033f && Mathf.Abs(local.z+.02f)<.033f &&
                           Mathf.Abs(Vector3.Dot(rb.rotation*X,root.right))>.995f) station=rung+1;
                    }
                    if(station!=0 && station!=p.station){p.station=station;RecordMotion(rb.position);}
                    break;
            }
        }
    }
}
