using System.Linq;
using Formosa.MR.HandTracking;
using Formosa.MR.InputSimulation;
using System.IO;
using Formosa.MR.Labs;
using Formosa.MR.Rehabilitation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Batch-only GPU verification. No mock surroundings or cameras are saved into the headset scene.
public static class ToonPreview
{
    const string Output = "Logs/ci/toon";
    public static void Render()
    {
        if (!Application.isBatchMode) throw new System.InvalidOperationException("Run scripts/toon-preview.sh");
        Directory.CreateDirectory(Output);
        // Audition the actual generated sample bank, without scene attenuation.
        using (var wav=new BinaryWriter(File.Create(Output+"/surfaces.wav")))
        {
            int bytes=SurfaceAudio.Rate*2*8;
            wav.Write("RIFF".ToCharArray()); wav.Write(36+bytes);
            wav.Write("WAVEfmt ".ToCharArray()); wav.Write(16); wav.Write((short)1); wav.Write((short)1);
            wav.Write(SurfaceAudio.Rate); wav.Write(SurfaceAudio.Rate*2); wav.Write((short)2); wav.Write((short)16);
            wav.Write("data".ToCharArray()); wav.Write(bytes);
            foreach (SurfaceAudio.Sound sound in System.Enum.GetValues(typeof(SurfaceAudio.Sound)))
            {
                var data=SurfaceAudio.Synthesize(sound);
                for(int i=0;i<SurfaceAudio.Rate;i++) wav.Write((short)(i<data.Length ? data[i]*22000 : 0));
            }
        }
        EditorSceneManager.OpenScene(RehabSceneBuilder.ScenePath);
        var scene = Object.FindFirstObjectByType<RehabSceneController>();
        var fx = Object.FindFirstObjectByType<Fx>();
        fx.PreviewShadows();
        Object.FindFirstObjectByType<StartMenu>().Show("hidden");
        scene.target.gameObject.SetActive(false);
        scene.tableVisual.SetActive(true);
        var table = scene.tableAnchor;
        var camera = new GameObject("Seated eyes").AddComponent<Camera>();
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.nearClipPlane = .03f;
        camera.fieldOfView = 54;
        camera.transform.position = table.TransformPoint(0,.46f,-.52f);
        camera.transform.LookAt(table.TransformPoint(0,.07f,0));
        var sign = scene.display;
        sign.head = camera.transform;
        sign.SetPaired(false);
        var pose = sign.TableSignPose();
        sign.transform.SetPositionAndRotation(pose.position,pose.rotation);
        sign.transform.localScale = Vector3.one * sign.tableScale;
        var rt = new RenderTexture(1440,960,24);
        camera.targetTexture = rt;
        var image = new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
        // A physical desk proxy 2 mm below the calibrated surface. Alternate
        // tones across the grain to stress-test hand-scale details on busy desks.
        var desk = GameObject.CreatePrimitive(PrimitiveType.Cube);
        desk.transform.position = table.position - Vector3.up*.022f;
        desk.transform.localScale = new Vector3(1.5f,.04f,.86f);
        var mat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
        desk.GetComponent<Renderer>().sharedMaterial = mat;
        var texture = new Texture2D(512,512);
        for (int y=0; y<512; y++)
        for (int x=0; x<512; x++)
        {
            float k = Mathf.PerlinNoise(x*.009f,y*.28f) + (y/64%2)*.16f;
            texture.SetPixel(x,y,Color.Lerp(new Color(.28f,.11f,.04f),new Color(1,.86f,.59f),k));
        }
        texture.Apply();
        var menu = Object.FindFirstObjectByType<StartMenu>();
        menu.head = camera.transform;
        foreach (string task in new[]{"main","calibration","sampling","review","categories","equipment","support","fit","bubbleHands","area","align","gross","fine","side","connect","controls","paused","switch-gear","switch-gross","switch-fine","gloves","physics","mechanical","assembly","tap","slide","gear-ladder","gear-wheel","gear-tower","gear-bike","gear-box","gear-turn","gear-stand","bubble"})
        {
            bool setup = task.StartsWith("switch-") || task is "main" or "sampling" or "calibration" or "equipment" or "support" or "fit" or "categories" or "bubbleHands" or "area" or "align" or "gross" or "fine" or "side" or "connect" or "controls" or "paused" or "review" or "gloves";
            scene.tableVisual.SetActive(task!="sampling" && task!="main" && task!="calibration");
            if (task=="review") scene.Calibrator.Begin("manual",new Pose(camera.transform.position,Quaternion.identity));
            if (task=="categories")
            {
                scene.Calibrator.Begin("manual",new Pose(camera.transform.position,Quaternion.identity));
                scene.ConfirmCalibration(out _);
            }
            camera.transform.rotation = setup ? Quaternion.identity : Quaternion.LookRotation(table.TransformPoint(0,.07f,0)-camera.transform.position);
            camera.fieldOfView = setup ? 78 : 54;
            menu.Show(task=="main" ? "main" : task=="connect" ? "connect" : "local");
            if (task is "bubbleHands" or "area" or "align") menu.Do("task:bubbles");
            if (task is "area" or "align")
            {
                menu.Do("hand:both");
                menu.Do("area:right");
                if(task=="align")
                {
                    var hands=new SimulatedHandSource();
                    scene.Hands=hands;
                    menu.Do("area:start");
                    hands.Set(Side.Left,new HandSample{palm=table.TransformPoint(-.025f,.22f,-.18f),palmNormal=table.right});
                    hands.Set(Side.Right,new HandSample{palm=table.TransformPoint(.025f,.22f,-.18f),palmNormal=-table.right});
                    for(int i=0;i<14;i++) menu.Align(.1f);
                }
            }
            if (task is "gross" or "fine" or "equipment" or "support") menu.Do(task);
            menu.Present(!setup);
            if (task is "area" or "align")
            {
                menu.Dock();
                camera.transform.LookAt(table.TransformPoint(0,.17f,-.07f));
                camera.fieldOfView=70;
            }
            if (task=="side")
            {
                menu.transform.Rotate(0,32,0);
                camera.transform.LookAt(menu.transform.position);
                camera.fieldOfView = 74;
            }
            menu.connectStatus.text = "請看向治療師手機或電腦上的 QR 碼";
            if (setup)
            {
                menu.localStatus.text = "請看向桌面，正在尋找桌子";
                sign.transform.localScale = Vector3.one * sign.headScale;
                sign.transform.SetPositionAndRotation(camera.transform.position+new Vector3(0,.05f,.9f),Quaternion.identity);
                if (task=="main") sign.ClearInstruction();
                else sign.ShowInstruction("請看向桌面，正在尋找桌子",0);
            }
            else
            {
                sign.transform.SetPositionAndRotation(pose.position,pose.rotation);
                sign.transform.localScale = Vector3.one * sign.tableScale;
            }
            var lab = setup ? null : LabCatalog.Create(task.StartsWith("gear-") ? "equipment" : task == "tap" || task == "slide" ? "tabletop" : task);
            if(lab is EquipmentLab)
            {
                var sim=new SimulatedHandSource();
                foreach(var side in new[]{Side.Left,Side.Right})
                {
                    var p=table.TransformPoint(side==Side.Left?-.1f:.1f,.1f,0);
                    FingerChain Finger(float x)=>new FingerChain(p+new Vector3(x,.09f,0),p,p,p+new Vector3(x,.18f,0));
                    sim.Set(side,new HandSample{wrist=p,index=Finger(-.03f),middle=Finger(0),little=Finger(.03f)});
                }
                lab.Begin(new LabContext{table=table,hands=sim,mode=task.Substring(5)});
                for(int i=0;i<21;i++) lab.Tick(.05f);
                camera.transform.LookAt(table.TransformPoint(0,task=="gear-ladder"?.19f:.09f,0));
                camera.fieldOfView=task=="gear-ladder"?46:36;
            }
            else if (lab != null)
                lab.Begin(new LabContext { table=table, mode=task=="slide" ? task : "", seed=33, say=sign.ShowInstruction });
            else if (!setup)
            {
                scene.bubbles.Configure(new Formosa.MR.AdaptiveBubble.BubbleSettings { hand="both" });
                scene.bubbles.SetForbidden(Enumerable.Range(0,scene.bubbles.Grid.Count).Where(i=>i!=scene.bubbles.Grid.Index(1,0,1) && i!=scene.bubbles.Grid.Index(3,0,1)).ToArray());
                scene.bubbles.ForceNext(scene.bubbles.Grid.Index(3,0,1));
                scene.bubbles.StartSet();
                sign.ShowInstruction("請伸手碰破泡泡",4);
            }
            if (task=="sampling")
            {
                var palms = new SimulatedHandSource();
                menu.Do("cal_hands");
                foreach (var side in new[]{Side.Left,Side.Right})
                    palms.Set(side,table.TransformPoint(side==Side.Left ? -.105f : .105f,.025f,-.18f));
                for (int j=0;j<15;j++) scene.Calibrator.Tick(palms,.1f);
                menu.Present(false);
                menu.Dock();
                camera.transform.LookAt(table.TransformPoint(0,.06f,-.12f));
                camera.fieldOfView = 60;
                ShowHands(camera.transform,(OvrHandSource)scene.handSourceBehaviour,table);
            }
            if (task=="review")
            {
                menu.Dock();
                sign.ShowInstruction("請核對桌面高度",4);
                sign.transform.localScale = Vector3.one*sign.tableScale;
                sign.transform.SetPositionAndRotation(pose.position,pose.rotation);
                camera.transform.LookAt(menu.transform.position);
                camera.fieldOfView = 51;
            }
            if (task is "controls" or "paused" || task.StartsWith("switch-"))
            {
                var hands = new SimulatedHandSource();
                scene.Hands = hands;
                if(task.StartsWith("switch-"))
                {
                    scene.ConfigureLab(12,"right","bike");
                    if(!scene.StartTask(task switch {"switch-gear"=>"equipment","switch-gross"=>"physics",_=>"mechanical"},out var error))
                        throw new System.Exception(error);
                    if(scene.ActiveLab is EquipmentLab active) active.UseFit(Vector2.one);
                }
                for(int idle=0;idle<20;idle++) menu.TrainingStep(true,.04f);
                foreach (var span in new[]{.24f,.21f,.14f,.055f,.085f})
                {
                    foreach (var side in new[]{Side.Left,Side.Right})
                    {
                        float signX = side==Side.Left ? -1 : 1;
                        hands.Set(side,new HandSample { palm=camera.transform.TransformPoint(signX*span*.5f,-.19f,.32f), palmNormal=-signX*camera.transform.right });
                    }
                    menu.TrainingStep(true,.04f);
                }
                if (!menu.ControlsOpen) throw new System.Exception("Clap menu did not open");
                menu.cue.text = task=="paused" ? "已暫停，按「繼續」返回訓練" : "按住圓盤，推進綠圈";
                menu.dockPauseLabel.text = task=="paused" ? "繼續" : "暫停";
                camera.fieldOfView = task.StartsWith("switch-") ? 74 : 54;
            }
            if (task=="gloves")
            {
                menu.Present(true);
                camera.fieldOfView = 43;
                ShowHands(camera.transform, (OvrHandSource)scene.handSourceBehaviour);
            }
            if(task=="fit")
            {
                menu.Present(true);
                menu.fitPanel.SetActive(true);
                menu.fitLabel.text="雙手攤開，保持一秒　65%";
            }
            sign.Arrange();
            foreach (var b in menu.buttons) b.Position(menu.transform.lossyScale.x,0);
            fx.PreviewShadows();
            Canvas.ForceUpdateCanvases();
            foreach (var text in Object.FindObjectsByType<TMPro.TMP_Text>(FindObjectsSortMode.None))
            {
                text.ForceMeshUpdate();
                if (text.isTextOverflowing) throw new System.Exception($"Overflow: {text.text}");
            }
            foreach (string bg in new[]{"light","dark","grain"})
            {
                camera.backgroundColor = bg=="dark" ? new Color(.09f,.09f,.11f) : new Color(.89f,.87f,.83f);
                mat.color = bg=="dark" ? new Color(.12f,.11f,.14f) : Color.white;
                mat.mainTexture = bg=="grain" ? texture : Texture2D.whiteTexture;
                Save(task+"-"+bg);
                if (bg=="dark" && setup && task!="gloves" && task!="side")
                {
                    var pos = camera.transform.position;
                    var rot = camera.transform.rotation;
                    var fov = camera.fieldOfView;
                    foreach (float angle in new[]{0f,32f})
                    {
                        camera.transform.position = menu.transform.position + menu.transform.rotation *
                            (Quaternion.Euler(0,angle,0)*Vector3.back*.52f);
                        camera.transform.LookAt(menu.transform.position);
                        camera.fieldOfView = 50;
                        Save(task+(angle==0 ? "-front" : "-angle"));
                        if(task=="equipment" && angle==0)
                        {
                            const int frames=96;
                            for(int i=0;i<frames;i++)
                            {
                                Save($"library-{i:000}");
                                foreach(var b in menu.buttons) b.Spin(2*Mathf.PI/(.72f*frames));
                            }
                        }
                    }
                    camera.transform.SetPositionAndRotation(pos,rot);
                    camera.fieldOfView = fov;
                }
            }
            if(lab is AssemblyLab board)
            {
                // Record the actual physics response, moving only the simulated pinch point.
                var oldMode=Physics.simulationMode;
                var sim=new SimulatedHandSource();
                try
                {
                    Physics.simulationMode=SimulationMode.Script;
                    board.Begin(new LabContext{table=table,hands=sim,seed=33});
                    Physics.SyncTransforms();
                    camera.fieldOfView=31;
                    camera.transform.LookAt(table.TransformPoint(.02f,.055f,.05f));
                    var start=board.PegLocal(0);
                    var over=board.HoleLocal(0)+Vector3.up*.09f;
                    var rim=over+Vector3.right*.022f;
                    int step=0;
                    var cursor=start;
                    void Drag(Vector3 end,int ticks,bool pinch=true)
                    {
                        var from=cursor;
                        for(int j=1;j<=ticks;j++)
                        {
                            cursor=Vector3.Lerp(from,end,(float)j/ticks);
                            sim.Set(Side.Right,new HandSample{pinchPoint=table.TransformPoint(cursor),rotation=table.rotation,pinch=pinch?1:0});
                            board.PhysicsStep(.01f);
                            Physics.Simulate(.01f);
                            board.Tick(.01f);
                            if(step++%5==0)
                            {
                                fx.PreviewShadows();
                                Save($"insert-{step/5:000}");
                            }
                        }
                    }
                    Drag(start,30);
                    Drag(start+Vector3.up*.091f,55);
                    Drag(rim,90);
                    Drag(rim-Vector3.up*.074f,45);
                    Drag(rim-Vector3.up*.074f,35);
                    Drag(rim,40);
                    Drag(over,35);
                    Drag(over-Vector3.up*.083f,70);
                    Drag(cursor,50,false);
                    Drag(cursor,12);
                    Drag(over,60);
                    Drag(over,30);
                }
                finally { Physics.simulationMode=oldMode; }
            }
            if (task=="sampling")
            {
                // Export two seconds of the actual guide, progress bar and shader for visual review.
                var palms = new SimulatedHandSource();
                menu.Do("cal_hands");
                foreach (var side in new[]{Side.Left,Side.Right})
                    palms.Set(side,table.TransformPoint(side==Side.Left ? -.105f : .105f,.025f,-.18f));
                mat.mainTexture = Texture2D.whiteTexture;
                mat.color = new Color(.12f,.11f,.14f);
                camera.backgroundColor = new Color(.09f,.09f,.11f);
                for (int frame=0;frame<=48;frame++)
                {
                    scene.Calibrator.Tick(palms,frame==0 ? 0 : frame==48 ? .042f : 1f/24);
                    menu.Present(false);
                    menu.Dock();
                    Canvas.ForceUpdateCanvases();
                    Save($"hold-{frame:000}");
                }
            }
            if (task=="gloves" || task=="sampling") Object.DestroyImmediate(camera.transform.Find("Gloves").gameObject);
            if(task.StartsWith("switch-")) scene.StopTask();
            lab?.End();
            void Save(string name)
            {
                foreach(var b in menu.buttons) if(b.miniature && b.rect.gameObject.activeInHierarchy) b.Frame(camera.transform.position);
                camera.Render();
                RenderTexture.active = rt;
                image.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);
                image.Apply();
                RenderTexture.active = null;
                File.WriteAllBytes($"{Output}/{name}.png",image.EncodeToPNG());
            }
        }
        foreach (var m in new[]{menu.grid.sharedMaterial,fx.solid,fx.glow,scene.bubbles.bubbleMaterial,menu.buttons[0].enamel.sharedMaterial,AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Rehab/Glove.mat")})
            if (!m.shader.isSupported || ShaderUtil.ShaderHasError(m.shader))
                throw new System.Exception(m.shader.name);
        camera.targetTexture = null;
        rt.Release();
    }

    // Use the reference FBXs bundled with Meta, never a synthetic hand mesh.
    static void ShowHands(Transform camera, OvrHandSource source, Transform desk = null)
    {
        var root = new GameObject("Gloves").transform;
        root.SetParent(camera,false);
        foreach (var side in new[]{Side.Left,Side.Right})
        {
            var file = $"Packages/com.meta.xr.sdk.core/Meshes/HandTracking/OpenXR{side}Hand.fbx";
            var hand = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(file),root).transform;
            // The SDK reference FBXs are authored in centimetres, unlike OVRMesh.
            hand.localScale *= .01f;
            var bones = hand.GetComponentsInChildren<Transform>(true);
            Vector3 Joint(string name) => bones.First(b=>b.name.EndsWith("XRHand_"+name)).position;
            var wrist = Joint("Wrist");
            var axis = Joint("MiddleProximal")-wrist;
            var normal = PalmMenuGesture.Normal(side,wrist,Joint("IndexProximal"),Joint("LittleProximal"));
            var facing = desk ? Quaternion.LookRotation(Vector3.down,desk.forward) :
                camera.rotation*Quaternion.LookRotation(Vector3.back,Vector3.up);
            hand.rotation = facing*Quaternion.Inverse(Quaternion.LookRotation(normal,axis))*hand.rotation;
            float x = side==Side.Left ? -.105f : .105f;
            hand.position += desk ? desk.TransformPoint(x,.024f,-.18f)-Joint("Palm") :
                camera.TransformPoint(x,-.10f,.4f)-Joint("Wrist");
            // Camera.Render runs without an animation update in batch mode.
            // Freeze the native rest pose for this capture only.
            var skin = hand.GetComponentInChildren<SkinnedMeshRenderer>();
            var mesh = new Mesh();
            skin.BakeMesh(mesh);
            skin.enabled = false;
            var snapshot = new GameObject("Native rest pose");
            snapshot.transform.SetParent(skin.transform,false);
            snapshot.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = snapshot.AddComponent<MeshRenderer>();
            if ((desk ? renderer.bounds.size.z : renderer.bounds.size.y) is < .12f or > .32f)
                throw new System.Exception($"Unexpected {side} hand bounds: {renderer.bounds}");
            renderer.sharedMaterial = source.leftHand.GetComponent<SkinnedMeshRenderer>().sharedMaterial;
            source.Paint(renderer,new HandSample{wrist=Joint("Wrist"),palm=Joint("Palm"),indexTip=Joint("IndexTip")},side);
        }
    }
}
