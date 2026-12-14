using UnityEngine;

namespace Formosa.MR.Labs
{
    // Through-bored collars on a solid base. Insertion is measured after the solver
    // has moved the peg. No target ever writes to a peg transform or velocity.
    public sealed class AssemblyLab : PhysicalLab
    {
        public override string Kind=>"assembly";
        public override string Title=>"捏取與組裝";
        public const int Count=3;
        public const float PegH=.070f, PegD=.032f, BoardTop=.036f;
        const float Floor=.008f, Bore=.0195f, Clearance=Bore-PegD*.5f;
        readonly Vector3[] holes=new Vector3[Count];
        readonly bool[] placed=new bool[Count], guided=new bool[Count];
        readonly float[] settled=new float[Count];
        static Mesh collar;
        public Vector3 HoleLocal(int i)=>holes[i];
        public Vector3 PegLocal(int i)=>L(parts[i].rb.position);
        public bool PegPlaced(int i)=>placed[i];

        // Revolve a rounded rectangular section. The interior is part of the same
        // surface used by PhysX, including the small radius on the mouth.
        static Mesh Collar()
        {
            if(collar) return collar;
            const int sides=56, corners=5, stride=4*corners;
            const float fillet=.0016f, outer=.039f;
            var vertices=new Vector3[stride*sides];
            var normals=new Vector3[vertices.Length];
            var indices=new int[vertices.Length*6];
            for(int i=0;i<sides;i++)
            {
                var radial=Quaternion.AngleAxis(i*360f/sides,Vector3.up)*Vector3.right;
                for(int j=0;j<stride;j++)
                {
                    int corner=j/corners;
                    float a=(corner+(j%corners)/(corners-1f))*Mathf.PI*.5f;
                    int k=i*stride+j;
                    normals[k]=radial*Mathf.Cos(a)+Vector3.up*Mathf.Sin(a);
                    vertices[k]=radial*(corner is 0 or 3?outer-fillet:Bore+fillet)
                        +Vector3.up*(corner<2?BoardTop-fillet:Floor+fillet)+fillet*normals[k];
                    int next=(i+1)%sides*stride;
                    int x=next+j,y=i*stride+(j+1)%stride,z=next+(j+1)%stride;
                    int t=k*6;
                    indices[t]=k; indices[t+1]=x; indices[t+2]=y;
                    indices[t+3]=y; indices[t+4]=x; indices[t+5]=z;
                }
            }
            return collar=new Mesh{name="Rounded open socket",vertices=vertices,normals=normals,triangles=indices};
        }

        protected override void Build()
        {
            parts.Clear();
            var centre=new Vector3(.04f*SideSign,Floor*.5f,.13f);
            var board=Fx.Make(PrimitiveType.Cube,root,centre,new Vector3(.32f,Floor,.105f),Palette.Sand,true);
            board.GetComponent<BoxCollider>().contactOffset=.0006f;
            var spots=new[]{-.13f,0f,.13f};
            for(int i=Count-1;i>0;i--)
            {
                int j=rng.Next(i+1);
                (spots[i],spots[j])=(spots[j],spots[i]);
            }
            for(int i=0;i<Count;i++)
            {
                var at=new Vector3(centre.x+(i-1)*.10f,0,centre.z);
                holes[i]=at+Vector3.up*BoardTop;
                var socket=Fx.Make(PrimitiveType.Sphere,root,at,Vector3.one,Palette.Pieces[i]);
                socket.name="Open socket "+i;
                socket.GetComponent<MeshFilter>().sharedMesh=Collar();
                var wall=socket.AddComponent<MeshCollider>();
                wall.sharedMesh=collar;
                wall.contactOffset=.0006f;
                Fx.Make(PrimitiveType.Cylinder,root,at+Vector3.up*Floor,new Vector3(.039f,.00015f,.039f),Palette.Ink);

                var peg=new GameObject("Peg "+i).transform;
                peg.SetParent(root,false);
                peg.localPosition=new Vector3(spots[i],PegH*.5f,-.075f);
                var surface=Fx.Make(PrimitiveType.Cylinder,peg,Vector3.zero,new Vector3(PegD,PegH*.5f,PegD),Palette.Pieces[i]);
                SoundingPart.Attach(surface,PrimitiveType.Cylinder,SurfaceAudio.Sound.Wood);
                // Flat ends and near-circular section. Each box is inscribed, never wider than the model.
                for(int j=0;j<8;j++)
                {
                    var strip=new GameObject("Section").transform;
                    strip.SetParent(peg,false);
                    strip.localRotation=Quaternion.AngleAxis(22.5f*j,Vector3.up);
                    var col=strip.gameObject.AddComponent<BoxCollider>();
                    col.size=new Vector3(PegD*Mathf.Cos(Mathf.PI/16),PegH,PegD*Mathf.Sin(Mathf.PI/16));
                    col.contactOffset=.0005f;
                }
                var body=Register(peg,Mount.Loose,.052f);
                body.station=-1; body.grasp=Grasp.Any;
                SoundingPart.Attach(peg.gameObject,PrimitiveType.Cylinder,SurfaceAudio.Sound.Wood).contactOnly=true;
                Fx.Shadow(peg,PegD*1.4f);
                placed[i]=guided[i]=false;
                settled[i]=0;
            }
            Expose("board","插孔板",new Vector2(.32f,.105f),()=>new Vector3(holes[1].x,0,holes[1].z),v=>
            {
                var d=new Vector3(v.x-holes[1].x,0,v.z-holes[1].z);
                ShiftChildren(new Vector3(holes[1].x,0,holes[1].z),new Vector2(.17f,.06f),d,PegTransforms());
                for(int k=0;k<Count;k++) holes[k]+=d;
            });
            for(int i=0;i<Count;i++)
            {
                int k=i;
                Expose("peg","柱子 "+(k+1),new Vector2(PegD,PegD),()=>L(parts[k].rb.position),v=>Place(parts[k].rb,new Vector3(v.x,PegH*.5f+.002f,v.z)));
            }
        }

        Transform[] PegTransforms()
        {
            var t=new Transform[parts.Count];
            for(int i=0;i<t.Length;i++) t[i]=parts[i].t;
            return t;
        }

        protected override void Next()
        {
            Step="insert";
            Say(ctx.mode=="any"?"將柱子插到孔底，再鬆手":"對準同色孔，插到孔底再鬆手");
        }
        protected override void Update(float dt) {}

        protected override void Observe(PartBody part,bool held,float dt)
        {
            int i=parts.IndexOf(part);
            var rb=part.rb;
            var centre=L(rb.position);
            var axis=root.InverseTransformDirection(rb.rotation*Vector3.up);
            if(axis.y<0) axis=-axis;
            var bottom=centre-axis*(PegH*.5f);
            int hole=-1;
            if(axis.y>.97f && bottom.y>=Floor-.002f && bottom.y<BoardTop-.012f)
            {
                var mouth=bottom+axis*((BoardTop-bottom.y)/axis.y);
                for(int j=0;j<Count;j++)
                    if(FlatDist(bottom,holes[j])<Clearance+.001f && FlatDist(mouth,holes[j])<Clearance+.001f)
                        hole=j;
            }
            if(hole<0)
            {
                guided[i]=held && (guided[i] || bottom.y>=BoardTop);
                part.station=-1;
                placed[i]=false;
                settled[i]=0;
                return;
            }
            // A drop from above can physically fall into a bore but isn't a guided insertion.
            if(held)
            {
                if(guided[i] && bottom.y<=Floor+.005f) part.station=hole;
                settled[i]=0;
                return;
            }
            guided[i]=false;
            if(part.station!=hole || placed[i] || bottom.y>Floor+.002f ||
               rb.linearVelocity.magnitude>.025f || rb.angularVelocity.magnitude>.5f)
            {settled[i]=0;return;}
            settled[i]+=dt;
            if(settled[i]<.20f) return;
            placed[i]=true;
            if(ctx.mode=="any" || hole==i) RecordMotion(rb.position);
            else Misses++;
        }
    }
}
