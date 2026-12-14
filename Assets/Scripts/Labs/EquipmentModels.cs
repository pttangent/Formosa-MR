using System.Collections.Generic;
using UnityEngine;
using Formosa.MR.HandTracking;

namespace Formosa.MR.Labs
{
    // Dimensions in mm. Only unit-scale pivots parent moving parts.
    public sealed partial class EquipmentLab
    {
        static readonly Color Navy=new Color32(48,69,92,255), Steel=new Color32(152,183,200,255),
            Ivory=Palette.Cream, Mint=new Color32(33,207,162,255);
        static Vector3 Mm(float x,float y,float z)=>new Vector3(x,y,z)*.001f;
        static Transform Pivot(Transform parent,string name,Vector3 at)
        {
            var t=new GameObject(name).transform;
            t.SetParent(parent,false);
            t.localPosition=at;
            return t;
        }
        static Transform Box(Transform p,Vector3 at,float x,float y,float z,Color c)
            => Fx.Make(PrimitiveType.Cube,p,at,Mm(x,y,z),c).transform;
        static Transform Rod(Transform p,Vector3 at,float d,float length,Color c,Vector3 axis)
        {
            var t=Fx.Make(PrimitiveType.Cylinder,p,at,Mm(d,length/2,d),c).transform;
            t.localRotation=Quaternion.FromToRotation(Vector3.up,axis);
            return t;
        }
        Transform Grip(Transform p,Vector3 at,Vector3 axis,int i,float length=86)
        {
            var t=Pivot(p,"Grip",at);
            float ratio=HandScale[i]/root.localScale.x;
            t.localScale=Vector3.one*ratio+axis*(1-ratio);
            var c=HandColors.For((Side)i);
            var sleeve=Rod(t,Vector3.zero,34,length,c,axis);
            if(!miniature) SoundingPart.Attach(sleeve.gameObject,PrimitiveType.Cylinder,SurfaceAudio.Sound.Polymer).mechanism=true;
            for(int s=-1;s<=1;s+=2)
            {
                Rod(t,axis*(s*length*.0005f),39,7,Navy,axis);
                Rod(t,axis*(s*(length/2-7)*.001f),35,3,Ivory,axis);
                Rod(t,axis*(s*(length/2+4)*.001f),24,4,Steel,axis);
            }
            return t;
        }

        // Swept circular section with a real bore. One shared mesh for all sizes.
        static Mesh torus;
        static Transform Hoop(Transform p,Vector3 at,float diameter,Color color)
        {
            const int n=64,m=16;
            if(!torus)
            {
                var v=new Vector3[n*m];
                var normals=new Vector3[v.Length];
                var indices=new int[v.Length*6];
                for(int i=0;i<n;i++)
                for(int j=0;j<m;j++)
                {
                    int k=i*m+j, a=((i+1)%n)*m+j,b=i*m+(j+1)%m,d=((i+1)%n)*m+(j+1)%m;
                    var radial=Quaternion.AngleAxis(i*360f/n,Vector3.up)*Vector3.right;
                    float theta=j*2*Mathf.PI/m;
                    normals[k]=radial*Mathf.Cos(theta)+Vector3.up*Mathf.Sin(theta);
                    v[k]=radial*.375f+normals[k]*.125f;
                    int t=k*6;
                    indices[t]=k; indices[t+1]=a; indices[t+2]=b;
                    indices[t+3]=b; indices[t+4]=a; indices[t+5]=d;
                }
                torus=new Mesh{name="Companion • rounded ring",vertices=v,normals=normals,triangles=indices};
            }
            var go=Fx.Make(PrimitiveType.Sphere,p,at,Vector3.one*(diameter*.001f),color);
            go.GetComponent<MeshFilter>().sharedMesh=torus;
            return go.transform;
        }

        void Base(float w,float depth)
        {
            Box(root,Mm(0,10,0),w-6,14,depth-6,Navy);
            Box(root,Mm(0,21,0),w,18,depth,Ivory);
            Box(root,Mm(0,20,-depth/2),48,7,3,Palette.Orange);
            for(int i=-1;i<=1;i+=2)
            for(int j=-1;j<=1;j+=2)
            {
                var foot=Rod(root,Mm(i*(w/2-25),4,j*(depth/2-25)),33,8,Navy,Vector3.up);
                if(!miniature) Fx.Shadow(foot,.09f);
                Rod(root,foot.localPosition+Mm(0,26,0),10,3,Steel,Vector3.up);
            }
        }
        readonly Transform[] grips=new Transform[2], pivots=new Transform[2], rings=new Transform[3];
        // Geometry from the difficulty settings, in mm. Defaults reproduce the original models.
        float RingDiameter=>Tuning.ringHole*2000;
        float WheelRadius=>Tuning.wheelRadius*1000;
        float ArmLength=>WheelRadius+70;
        float FirstRung=>Tuning.firstRung*1000;
        float Spacing=>Tuning.rungSpacing*1000;
        float RackTop=>FirstRung+(Tuning.rungs-1)*Spacing+40;
        float ArmCentre=>(40-WheelRadius)*.5f*.001f;
        static readonly Vector3 X=Vector3.right,Y=Vector3.up,Z=Vector3.forward;
        bool miniature;

        // Build the same geometry as the full-size mechanism, then batch its stationary
        // parts by enamel colour. No interaction, audio or table shadows on these copies.
        public static Transform Miniature(Transform cap,string mode)
        {
            var stand=Pivot(cap,"Turntable",new Vector3(0,16,-42));
            var model=Pivot(stand,"Miniature",Vector3.zero);
            var source=Pivot(model,"Parts",Vector3.zero);
            var gear=new EquipmentLab { root=source,ctx=new LabContext{mode=mode},Step=mode,
                HandScale=Vector2.one,miniature=true };
            if(System.Array.IndexOf(Modes,mode)>=0) gear.Model();
            else Illustration(source,mode);
            if(mode=="bike") gear.pivots[1].localRotation=Quaternion.AngleAxis(180,X);
            if(mode=="wheel") gear.pivots[0].localRotation=Quaternion.AngleAxis(-52,Y);
            if(mode=="box") gear.PlaceSleds();
            if(mode=="stand")
            {
                // Physical support shown only in the selection icon.
                Box(source,Mm(0,-14,0),386,28,232,Ivory);
                for(int s=-1;s<=1;s+=2)
                {
                    Box(source,Mm(s*148,-91,0),34,136,46,Steel);
                    Box(source,Mm(s*148,-162,0),53,26,214,Navy);
                }
                Fx.Tint(gear.pads[0].GetComponent<Renderer>(),Mint);
            }
            var batches=new Dictionary<Color,List<CombineInstance>>();
            var props=new MaterialPropertyBlock();
            Material material=null;
            foreach(var filter in source.GetComponentsInChildren<MeshFilter>())
            {
                var renderer=filter.GetComponent<MeshRenderer>();
                material=renderer.sharedMaterial;
                renderer.GetPropertyBlock(props);
                var color=props.GetColor("_BaseColor");
                if(!batches.TryGetValue(color,out var parts)) batches[color]=parts=new List<CombineInstance>();
                parts.Add(new CombineInstance{mesh=filter.sharedMesh,transform=model.worldToLocalMatrix*filter.transform.localToWorldMatrix});
            }
            source.gameObject.SetActive(false);
            Fx.DestroyNow(source.gameObject);
            foreach(var batch in batches)
            {
                var go=Pivot(model,"Enamel parts",Vector3.zero).gameObject;
                var mesh=new Mesh{name="Preview "+mode, indexFormat=UnityEngine.Rendering.IndexFormat.UInt32};
                mesh.CombineMeshes(batch.Value.ToArray());
                go.AddComponent<MeshFilter>().sharedMesh=mesh;
                var renderer=go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial=material;
                renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                Fx.Tint(renderer,batch.Key);
            }
            float scale=mode switch {"ladder"=>137,"bike"=>172,"turn"=>177,"box"=>156,"wheel"=>192,_=>185};
            float centre=mode switch {"ladder"=>.19f,"stand"=>-.08f,"wheel"=>.07f,"bike"=>.12f,"turn"=>.11f,_=>.09f};
            model.localScale=Vector3.one*scale;
            model.localPosition=Vector3.down*(centre*scale);
            return stand;
        }

        // Small still-life models of the other exercises, in the same local units.
        static void Illustration(Transform t,string mode)
        {
            if(mode is "left" or "right" or "both")
            {
                for(int i=0;i<2;i++)
                {
                    if(mode!="both" && (mode=="left")!=(i==0)) continue;
                    float d=mode=="both"?168:220;
                    var p=Mm(mode=="both"?(i==0?-83:83):0,i==0?96:124,0);
                    Fx.Make(PrimitiveType.Sphere,t,p,Vector3.one*(d*.001f),HandColors.For((Side)i));
                    Fx.Make(PrimitiveType.Sphere,t,p+Mm(-.18f*d,.25f*d,-.38f*d),Vector3.one*(d*.00016f),Ivory);
                }
                return;
            }
            Box(t,Mm(0,19,0),390,38,228,Navy);
            Box(t,Mm(0,42,0),380,18,220,Ivory);
            switch(mode)
            {
                case "physics":
                    Box(t,Mm(-83,123,0),144,144,144,Palette.Sky);
                    Box(t,Mm(87,54,0),152,10,152,Mint);
                    break;
                case "tabletop":
                    Rod(t,Mm(-90,77,0),132,54,Palette.Sky,Y);
                    Rod(t,Mm(-90,109,0),104,12,Navy,Y);
                    Hoop(t,Mm(90,68,0),160,Mint);
                    break;
                case "mechanical":
                    Rod(t,Mm(-104,77,0),120,54,Navy,Y);
                    Rod(t,Mm(-104,115,0),102,36,Palette.Red,Y);
                    Rod(t,Mm(0,89,0),78,90,Steel,Y);
                    Box(t,Mm(0,137,0),12,12,64,Navy);
                    Rod(t,Mm(98,121,0),29,150,Navy,Y);
                    Fx.Make(PrimitiveType.Sphere,t,Mm(98,206,0),Vector3.one*.095f,Palette.Sky);
                    break;
                case "assembly":
                    for(int i=-1;i<=1;i++)
                    {
                        var color=i<0?Palette.Sky:i>0?Mint:Palette.Gold;
                        Hoop(t,Mm(i*115,65,0),110,color);
                        Rod(t,Mm(i*115,i==0?191:114,0),52,126,color,Y);
                    }
                    break;
            }
        }

        void Model()
        {
            if(Step=="stand")
            {
                for(int i=0;i<3;i++)
                {
                    var at=Mm((i-1)*125,5,i==1?45:-45);
                    Rod(root,at,96,10,Navy,Y);
                    pads[i]=Rod(root,at+Mm(0,10,0),82,10,i==0?Palette.Sky:i==1?Palette.Gold:Palette.Orange,Y);
                }
                return;
            }
            float stroke=Tuning.boxStroke*1000, span=Tuning.towerSpan*1000;
            Base(Step switch {"wheel"=>2*WheelRadius+120,"tower"=>Mathf.Max(420,span+220),_=>420},
                Step switch {"box"=>stroke+140,"wheel"=>2*WheelRadius+120,"bike"=>236,_=>174});
            if(Step=="wheel")
            {
                float r=WheelRadius;
                Rod(root,Mm(0,40,0),2*r+84,20,Navy,Y);
                Rod(root,Mm(0,51,0),2*r+67,8,Steel,Y);
                Rod(root,Mm(0,56,0),2*r+26,5,Ivory,Y);
                for(int k=0;k<24;k++)
                {
                    var q=Quaternion.AngleAxis(k*15,Y);
                    Box(root,Mm(0,56,0)+q*Mm(0,0,r+22),5,3,12,k%6==0?Mint:Navy).localRotation=q;
                }
                pivots[0]=Pivot(root,"Wheel",Mm(0,69,0));
                Box(pivots[0],new Vector3(0,0,ArmCentre),36,16,ArmLength,Navy);
                Rod(pivots[0],Vector3.zero,66,32,Steel,Y);
                Rod(pivots[0],Mm(0,18,0),42,9,Palette.Orange,Y);
                grips[0]=Grip(pivots[0],Mm(0,53,-r),Y,ctx.side=="left"?0:1);
                return;
            }
            if(Step=="tower")
            {
                float d=RingDiameter, rest=44+d/8;
                for(int i=0;i<2;i++)
                {
                    float x=(i==0?-.5f:.5f)*span, up=i==1?Tuning.towerRise*1000:0;
                    // Riser under the target spindle: lifting a ring higher trains shoulder flexion.
                    if(up>1) Box(root,Mm(x,30+up/2,0),70,up,70,Steel);
                    Rod(root,Mm(x,37+up,0),121,14,Navy,Y);
                    Rod(root,Mm(x,110+up,0),24,147,Steel,Y);
                    Rod(root,Mm(x,182+up,0),25,14,Navy,Y);
                    rings[i]=Hoop(root,Mm(x,rest+up,0),d,i==0?Palette.Sky:Palette.Gold);
                }
                rings[2]=Hoop(root,Mm(-.5f*span,rest+d/4+1,0),d,Palette.Orange);
                return;
            }
            if(Step=="ladder")
            {
                pivots[0]=Pivot(root,"Crossbar",Mm(0,FirstRung+18,-32));
                Rod(pivots[0],Vector3.zero,19,380,Steel,X);
                Box(root,Mm(0,RackTop,28),344,24,32,Navy);
            }
            if(Step=="bike")
            {
                Box(root,Mm(0,102,0),84,150,100,Navy);
                Rod(root,Mm(0,161,0),157,91,Ivory,X);
                Rod(root,Mm(0,161,0),142,98,Steel,X);
                Rod(root,Mm(0,161,0),121,102,Navy,X);
                Rod(root,Mm(0,161,0),34,150,Steel,X);
            }
            for(int i=0;i<2;i++)
            {
                int s=i*2-1;
                Color c=HandColors.For((Side)i);
                switch(Step)
                {
                    case "ladder":
                        float post=RackTop-12-27.5f;
                        Box(root,Mm(s*156,27.5f+post/2,28),34,post,35,Steel);
                        Box(root,Mm(s*156,50,28),60,42,92,Navy);
                        for(int j=0;j<Tuning.rungs;j++)
                        {
                            float y=FirstRung+j*Spacing;
                            Box(root,Mm(s*156,y,-13),30,16,76,Ivory);
                            Box(root,Mm(s*156,y+4,-53),31,24,11,c);
                        }
                        grips[i]=Grip(pivots[0],Mm(s*85,0,0),X,i,102);

                        break;
                    case "bike":
                        pivots[i]=Pivot(root,"Crank",Mm(s*70,161,0));
                        Box(pivots[i],Mm(0,0,36),17,30,101,c);
                        Rod(pivots[i],Vector3.zero,45,24,Navy,X);
                        Rod(pivots[i],Mm(s*12,0,0),24,6,Steel,X);
                        Rod(pivots[i],Mm(s*12,0,72),19,40,Steel,X);
                        grips[i]=Grip(pivots[i],Mm(s*67,0,72),X,i);
                        break;
                    case "box":
                        pivots[i]=Pivot(root,"Incline",Mm(s*96,63,0));
                        pivots[i].localRotation=Quaternion.Euler(-10,0,0);
                        Box(root,Mm(s*96,54,stroke/2+42),145,53,27,Navy);
                        Box(pivots[i],Vector3.zero,156,16,stroke+120,Steel);
                        for(int j=-1;j<=1;j+=2)
                        {
                            Rod(pivots[i],Mm(j*50,11,0),12,stroke+89,Navy,Z);
                            Box(pivots[i],Mm(0,16,j*(stroke/2+50)),152,24,15,Navy);
                        }
                        var sled=Pivot(pivots[i],"Carriage",Vector3.zero);
                        Box(sled,Mm(0,29,0),137,32,78,Ivory);
                        for(int j=-1;j<=1;j+=2) Box(sled,Mm(j*53,65,0),17,68,32,c);
                        grips[i]=Grip(sled,Mm(0,96,0),X,i);

                        break;
                    case "turn":
                        Box(root,Mm(100*s,80,29),65,100,49,Steel);
                        var hub=Mm(100*s,134,26);
                        Rod(root,hub,177,48,Navy,Z);
                        Rod(root,hub-Z*.025f,160,12,Ivory,Z);
                        Rod(root,hub-Z*.035f,119,11,Steel,Z);
                        pivots[i]=Pivot(root,"Spindle",hub-Z*.042f);
                        for(int j=-1;j<=1;j+=2)
                            Rod(pivots[i],Mm(0,j*52,-28),19,65,Navy,Z);
                        grips[i]=Grip(pivots[i],Mm(0,0,-61),Y,i,98);

                        break;
                }
            }
        }
    }
}
