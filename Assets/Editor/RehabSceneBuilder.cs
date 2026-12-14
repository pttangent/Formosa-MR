using System.IO;
using Formosa.MR.AdaptiveBubble;
using Formosa.MR.HandTracking;
using Formosa.MR.Rehabilitation;
using Formosa.MR.RemoteControl;
using Meta.XR;
using Meta.XR.EnvironmentDepth;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

// Builds Assets/Scenes/MRRehabilitation.unity — the MR Rehabilitation Scene (headset side, hosts the session).
// Headless entry: scripts/scene.sh RehabSceneBuilder.Build  (SceneBuilder.Build runs it too)
public static class RehabSceneBuilder
{
    public const string ScenePath = "Assets/Scenes/MRRehabilitation.unity";
    const string MatDir = "Assets/Materials/Rehab";
    const string CorePkg = "Packages/com.meta.xr.sdk.core/Prefabs/";

    public static void Build()
    {
        Directory.CreateDirectory("Assets/Scenes");
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        var light = new GameObject("Directional Light").AddComponent<Light>();
        light.type = LightType.Directional;
        light.transform.rotation = Quaternion.Euler(50, -30, 0);

        // --- Meta camera rig with passthrough and hands
        var rig = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(CorePkg + "OVRCameraRig.prefab"));
        rig.name = "OVRCameraRig";
        var ovr = rig.GetComponent<OVRManager>();
        var mobile = AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset>("Assets/Settings/Mobile_RPAsset.asset");
        mobile.renderScale = 1.3f;
        mobile.msaaSampleCount = 4;
        EditorUtility.SetDirty(mobile);
        SetInt(ovr, "_sharpenType", (int)OVRPlugin.LayerSharpenType.Quality);
        ovr.isInsightPassthroughEnabled = true;
        SetBool(ovr, "requestScenePermissionOnStartup", true);   // scene model + depth for table detection
        rig.AddComponent<OVRPassthroughLayer>();
        var centerEye = rig.transform.Find("TrackingSpace/CenterEyeAnchor");
        var cam = centerEye.GetComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0, 0, 0, 0);   // transparent so passthrough shows
        cam.nearClipPlane = 0.05f;

        Directory.CreateDirectory(MatDir);
        var glove = Mat("Glove", FormosaUiKit.Page);
        var handSource = rig.AddComponent<OvrHandSource>();
        var handPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CorePkg + "OVRHandPrefab.prefab");
        foreach (var left in new[] { true, false })
        {
            var anchor = rig.transform.Find(left ? "TrackingSpace/LeftHandAnchor" : "TrackingSpace/RightHandAnchor");
            var hand = (GameObject)PrefabUtility.InstantiatePrefab(handPrefab, anchor);
            hand.GetComponent<SkinnedMeshRenderer>().sharedMaterial = glove;
            hand.name = left ? "LeftHand" : "RightHand";
            SetInt(hand.GetComponent<OVRHand>(), "HandType", left ? 0 : 1);                  // OVRHand.Hand.HandLeft / HandRight
            SetInt(hand.GetComponent<OVRSkeleton>(), "_skeletonType", left ? 4 : 5);        // XRHandLeft / XRHandRight (OpenXR)
            SetInt(hand.GetComponent<OVRMesh>(), "_meshType", left ? 4 : 5);                // XRHandLeft / XRHandRight
            if (left) { handSource.leftHand = hand.GetComponent<OVRHand>(); handSource.leftSkeleton = hand.GetComponent<OVRSkeleton>(); }
            else { handSource.rightHand = hand.GetComponent<OVRHand>(); handSource.rightSkeleton = hand.GetComponent<OVRSkeleton>(); }
        }

        // --- preview camera: virtual layer only, rendered to a texture on demand
        var previewGo = new GameObject("PreviewCamera");
        previewGo.transform.SetParent(centerEye, false);
        var preview = previewGo.AddComponent<Camera>();
        preview.stereoTargetEye = StereoTargetEyeMask.None;
        preview.clearFlags = CameraClearFlags.SolidColor;
        preview.backgroundColor = new Color(0.07f, 0.09f, 0.1f, 1);
        preview.fieldOfView = 80;
        preview.nearClipPlane = 0.05f;
        preview.depth = -10;
        preview.enabled = false;

        // --- materials
        Directory.CreateDirectory(MatDir);
        var surfaceMat = Mat("TableSurface", new Color(0.12f, 0.44f, 0.41f, 0.28f));
        var edgeMat = Mat("TableEdge", new Color(0.12f, 0.44f, 0.41f, 0.9f));
        var objMats = new[] { Mat("ObjectA", new Color(0.93f, 0.55f, 0.24f, 1)), Mat("ObjectB", new Color(0.29f, 0.56f, 0.85f, 1)), Mat("ObjectC", new Color(0.55f, 0.76f, 0.29f, 1)) };
        var targetIdle = Mat("TargetIdle", new Color(1f, 0.82f, 0.2f, 0.85f));
        var targetHit = Mat("TargetHit", new Color(0.3f, 0.9f, 0.5f, 0.95f));
        var bubbleMat = Mat("Bubble", new Color(0.35f, 0.8f, 1f, 0.58f));
        var popMat = ParticleMat("BubblePop");

        // --- table anchor (pose from calibration), surface collider coincides with the real table top
        var table = new GameObject("TableAnchor").transform;
        table.position = new Vector3(0, 0.75f, 0.45f);
        var visual = new GameObject("TableVisual");
        visual.transform.SetParent(table, false);
        var surface = GameObject.CreatePrimitive(PrimitiveType.Cube);
        surface.name = "Surface";
        surface.transform.SetParent(visual.transform, false);
        surface.transform.localScale = new Vector3(0.9f, 0.02f, 0.6f);
        surface.transform.localPosition = new Vector3(0, -0.01f, 0);
        surface.GetComponent<Renderer>().sharedMaterial = surfaceMat;
        foreach (var (pos, scale) in new[] {
            (new Vector3(0, 0, 0.3f), new Vector3(0.9f, 0.004f, 0.006f)), (new Vector3(0, 0, -0.3f), new Vector3(0.9f, 0.004f, 0.006f)),
            (new Vector3(0.45f, 0, 0), new Vector3(0.006f, 0.004f, 0.6f)), (new Vector3(-0.45f, 0, 0), new Vector3(0.006f, 0.004f, 0.6f)) })
        {
            var e = GameObject.CreatePrimitive(PrimitiveType.Cube);
            e.name = "Edge";
            Object.DestroyImmediate(e.GetComponent<Collider>());
            e.transform.SetParent(visual.transform, false);
            e.transform.localPosition = pos; e.transform.localScale = scale;
            e.GetComponent<Renderer>().sharedMaterial = edgeMat;
        }
        var target = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        target.name = "TouchTarget";
        Object.DestroyImmediate(target.GetComponent<Collider>());
        target.GetComponent<Renderer>().sharedMaterial = targetIdle;
        var objects = new GameObject("Objects").transform;

        // --- automatic table detection: MRUK scene model (Space Setup), else depth raycasts
        PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Packages/com.meta.xr.mrutilitykit/Core/Tools/MRUK.prefab"));
        var depthGo = new GameObject("EnvironmentDepth");
        depthGo.AddComponent<EnvironmentDepthManager>();
        var raycaster = depthGo.AddComponent<EnvironmentRaycastManager>();
        raycaster.enabled = false;   // turned on only while searching
        var detector = depthGo.AddComponent<TableDetector>();
        detector.head = centerEye; detector.raycaster = raycaster;

        // --- patient display (world-space canvas)
        var display = BuildDisplay(centerEye);
        display.table = table; display.tableVisual = visual;

        // --- scene controller + session host
        var rehab = new GameObject("MRRehabilitation");
        var ctrl = rehab.AddComponent<RehabSceneController>();
        ctrl.tableAnchor = table; ctrl.tableVisual = visual; ctrl.objectsRoot = objects; ctrl.target = target.transform;
        ctrl.head = centerEye; ctrl.display = display; ctrl.objectMaterials = objMats;
        ctrl.targetIdle = targetIdle; ctrl.targetHit = targetHit; ctrl.handSourceBehaviour = handSource;
        ctrl.detector = detector;
        ctrl.exploreObjects = true;
        var bubbleGame = rehab.AddComponent<BubbleGame>();
        bubbleGame.table = table; bubbleGame.bubbleMaterial = bubbleMat; bubbleGame.popMaterial = popMat;
        ctrl.bubbles = bubbleGame; display.bubbles = bubbleGame;
        var host = rehab.AddComponent<SessionHost>();
        host.scene = ctrl; host.display = display; host.previewCamera = preview;

        // --- start menu: 直接開始 / 連結治療師 (fingertip buttons)
        BuildStartMenu(centerEye, ctrl, host);

        // --- feedback: success rings, sounds, fingertip shadows on the table
        var fx = new GameObject("Feedback").AddComponent<Formosa.MR.Labs.Fx>();
        fx.solid = Mat("LabSolid", Color.white);
        fx.glow = Mat("LabGlow", new Color(1, 1, 1, 0.85f));
        fx.table = table;
        ctrl.fx = fx;
        fx.gameObject.AddComponent<Formosa.MR.Labs.SurfaceAudio>();
        Formosa.MR.Labs.SoundingPart.Attach(target,PrimitiveType.Cylinder,Formosa.MR.Labs.SurfaceAudio.Sound.Polymer);

        EditorSceneManager.SaveScene(scene, ScenePath);
        Debug.Log($"[RehabSceneBuilder] Saved {ScenePath}");
    }

    static void SetInt(Object o, string field, int value)
    {
        var so = new SerializedObject(o);
        var p = so.FindProperty(field);
        if (p == null) { Debug.LogError($"[RehabSceneBuilder] {o.GetType().Name}.{field} not found"); return; }
        p.intValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static void SetBool(Object o, string field, bool value)
    {
        var so = new SerializedObject(o);
        var p = so.FindProperty(field);
        if (p == null) { Debug.LogError($"[RehabSceneBuilder] {o.GetType().Name}.{field} not found"); return; }
        p.boolValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static Material ParticleMat(string name)
    {
        var path = $"{MatDir}/{name}.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null) { mat = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit")); AssetDatabase.CreateAsset(mat, path); }
        mat.SetColor("_BaseColor", new Color(0.85f, 0.97f, 1f, 1f));
        mat.SetFloat("_Surface", 1); mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static Material Mat(string name, Color c)
    {
        var path = $"{MatDir}/{name}.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null) { mat = new Material(Shader.Find("Universal Render Pipeline/Unlit")); AssetDatabase.CreateAsset(mat, path); }
        var shader = name switch
        {
            "CalibrationGrid" => "Formosa/CalibrationGrid",
            "Glove" => "Formosa/Glove",
            "Bubble" => "Formosa/Pearl Bubble",
            "LabGlow" or "SignShadow" => "Formosa/Feedback",
            "TableSurface" => "Universal Render Pipeline/Unlit",
            _ => "Formosa/Companion Toon"
        };
        mat.shader = Shader.Find(shader);
        mat.renderQueue = -1;
        mat.SetColor("_BaseColor", c);
        if (shader == "Universal Render Pipeline/Unlit")
        {
            mat.SetFloat("_Surface", 1); mat.SetFloat("_Blend", 0);
            mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        }
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static StartMenu BuildStartMenu(Transform head, RehabSceneController ctrl, SessionHost host)
    {
        var root = new GameObject("StartMenu", typeof(RectTransform), typeof(Canvas));
        root.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        var rt = (RectTransform)root.transform;
        rt.sizeDelta = new Vector2(440, 360);
        rt.localScale = Vector3.one * 0.001f;   // 1 px = 1 mm: buttons are fingertip-sized (≥ 60 mm wide)
        rt.position = new Vector3(0, 1.1f, 0.42f);
        var m = root.AddComponent<StartMenu>();
        m.clap = root.AddComponent<ClapSequence>();
        m.head = head; m.scene = ctrl; m.host = host;

        Transform Panel(string name, Vector2 size)
        {
            var holder = FormosaUiKit.Rect(name, root.transform, Vector2.zero, size);
            FormosaUiKit.Plate(holder,size,FormosaUiKit.PanelRadius);
            return holder;
        }

        // --- main: two big choices
        var main = Panel("MainPanel", new Vector2(440, 330)); m.mainPanel = main.gameObject;
        FormosaUiKit.Heading(main, "FORMOSA MR", "手部復健訓練", 116, 372);
        FormosaUiKit.Button(m, main, "local", "直接開始", "自己練習", new Vector2(-99, -12), new Vector2(174, 106), true);
        FormosaUiKit.Button(m, main, "connect", "連結治療師", "掃描治療師的 QR", new Vector2(99, -12), new Vector2(174, 106), false);
        FormosaUiKit.Label(main, "伸出食指，輕按到聽見「喀」一聲", 13, new Vector2(0, -112), new Vector2(350, 20), FormosaUiKit.Muted, TextAnchor.MiddleCenter, FontStyle.Normal);

        // --- connect: scanning status
        var connect = Panel("ConnectPanel", new Vector2(440, 330)); m.connectPanel = connect.gameObject;
        FormosaUiKit.Heading(connect, "CONNECT", "連結治療師", 116, 372);
        var statusCard = FormosaUiKit.Badge("Status",connect,new Vector2(0,4),new Vector2(374,86));
        m.connectStatus = FormosaUiKit.Label(statusCard.transform, "", 16, Vector2.zero, new Vector2(330, 76), FormosaUiKit.Ink, TextAnchor.MiddleCenter, FontStyle.Normal);
        FormosaUiKit.Button(m, connect, "rescan", "重新掃描", null, new Vector2(-96, -95), new Vector2(160, 56), true);
        FormosaUiKit.Button(m, connect, "cancel", "返回", null, new Vector2(96, -95), new Vector2(160, 56), false);

        // One solid at a time. Review is a small desk-side control, leaving the surface visible.
        Transform Page(string id, string step, string title)
        {
            var page = Panel(id,new Vector2(440,350));
            FormosaUiKit.Heading(page,step,title,129,374);
            return page;
        }
        void Key(Transform page,string action,string title,string hint,float x,float y,float w,float h,bool primary)
            => FormosaUiKit.Button(m,page,action,title,hint,new Vector2(x,y),new Vector2(w,h),primary);
        var local = Page("Calibration","01   /   自己練習","校準桌面");
        m.localPanel = local.gameObject;
        m.localStatus = FormosaUiKit.Label(local,"請先選擇校準方式",18,new Vector2(0,68),new Vector2(374,30),FormosaUiKit.Ink,TextAnchor.MiddleLeft);
        Key(local,"cal_auto","自動找桌面","掃描附近的桌子",99,-18,174,80,false);
        Key(local,"cal_hands","手掌校準","雙手平放兩秒",-99,-18,174,80,true);
        Key(local,"menu","主選單",null,0,-110,164,54,false);

        var guide = Panel("PlaceHands",new Vector2(390,188));
        m.guidePanel = guide.gameObject;
        m.handCue = FormosaUiKit.Label(guide,"雙手攤開，掌心朝下平放",19,new Vector2(-30,53),new Vector2(270,32),FormosaUiKit.Ink,TextAnchor.MiddleLeft);
        m.percent = FormosaUiKit.Label(guide,"0%",18,new Vector2(140,53),new Vector2(64,30),FormosaUiKit.Action);
        var track = FormosaUiKit.Rect("Track",guide,new Vector2(0,12),new Vector2(330,12));
        track.localPosition += Vector3.back*2;
        PanelGeometry.Plate(track,track.sizeDelta,5,3,FormosaUiKit.Chip,FormosaUiKit.CardDrop);
        m.fill = FormosaUiKit.Rect("Fill",track,Vector2.zero,track.sizeDelta);
        m.fill.localPosition = Vector3.back*4;
        PanelGeometry.Plate(m.fill,track.sizeDelta,5,4,FormosaUiKit.Accent,FormosaUiKit.AccentDrop);
        Key(guide,"retry","取消",null,0,-45,116,44,false);
        var grid = GameObject.CreatePrimitive(PrimitiveType.Quad);
        grid.name = "CalibrationGrid";
        Object.DestroyImmediate(grid.GetComponent<Collider>());
        grid.transform.localScale = new Vector3(.56f,.32f,1);
        m.grid = grid.GetComponent<Renderer>();
        m.grid.sharedMaterial = Mat("CalibrationGrid",FormosaUiKit.Accent);
        grid.SetActive(false);
        guide.gameObject.SetActive(false);

        var review = Panel("CheckSurface",new Vector2(400,302));
        m.reviewPanel = review.gameObject;
        m.heightLabel = FormosaUiKit.Label(review,"桌面高度　0 mm",23,new Vector2(0,102),new Vector2(340,38),FormosaUiKit.Ink);
        Key(review,"lower","-2 mm",null,-118,13,104,62,false);
        Key(review,"zero","歸零",null,0,13,90,62,false);
        Key(review,"raise","+2 mm",null,118,13,104,62,false);
        Key(review,"retry","重新校準",null,-90,-82,160,66,false);
        Key(review,"cal_ok","確認桌面",null,90,-82,160,66,true);

        var categories = Panel("Categories",new Vector2(506,408));
        FormosaUiKit.Heading(categories,"02   /   自己練習","選擇訓練類別",158,440);
        m.categories = categories.gameObject;
        FormosaUiKit.Label(categories,"訓練中，拍手一次開啟選單",14,new Vector2(113,144),new Vector2(216,38),FormosaUiKit.Action);
        Key(categories,"gross","桌面動作","搬運、滑動",-116,43,208,76,true);
        Key(categories,"fine","精細動作","旋轉、組裝",116,43,208,76,true);
        Key(categories,"task:bubbles","空間伸手","自適應泡泡",-116,-56,208,76,true);
        Key(categories,"equipment","復健器材庫","選擇器材、校準手型",116,-56,208,76,true);
        Key(categories,"height","桌面高度",null,-156,-148,130,50,false);
        Key(categories,"retry","重新校準",null,0,-148,130,50,false);
        Key(categories,"menu","主選單",null,156,-148,130,50,false);

        var library=Panel("Equipment",new Vector2(724,442));
        m.equipmentPanel=library.gameObject;
        FormosaUiKit.Heading(library,"03   /   選擇器材","復健器材庫",175,660);
        FormosaUiKit.Label(library,"藍色左手　橘色右手　｜　雙手攤開校準尺寸",16,new Vector2(145,158),new Vector2(370,34),FormosaUiKit.Action);
        for(int i=0;i<7;i++)
        {
            string action=i==6?"support":"gear:"+Formosa.MR.Labs.EquipmentLab.Modes[i];
            var key=FormosaUiKit.Button(m,library,action,Formosa.MR.Labs.EquipmentLab.Titles[i],null,
                new Vector2((i%4-1.5f)*172,33-(i/4)*156),new Vector2(148,132),true);
            key.label.rectTransform.anchoredPosition=new Vector2(0,-39);
            key.label.fontSize=key.label.fontSizeMax=20;
            key.label.fontSizeMin=17;
            key.label.rectTransform.sizeDelta=new Vector2(124,30);
        }
        Key(library,"categories","返回分類",null,258,-123,148,132,false);

        var support=Page("Support","站立桌","確認實體支撐");
        m.supportPanel=support.gameObject;
        FormosaUiKit.Label(support,"請治療師確認實體站立桌已就位。\n虛擬目標無法支撐身體。",18,Vector2.zero,new Vector2(380,78),FormosaUiKit.Ink);
        Key(support,"equipment","返回",null,-99,-103,170,60,false);
        Key(support,"gear:stand","已確認，開始",null,99,-103,170,60,true);

        var fit=Panel("HandFit",new Vector2(404,138));
        m.fitPanel=fit.gameObject;
        FormosaUiKit.Heading(fit,"器材庫   /   尺寸","校準雙手",29,338);
        m.fitLabel=FormosaUiKit.Label(fit,"雙手攤開，保持一秒　0%",18,new Vector2(0,-34),new Vector2(338,32),FormosaUiKit.Ink,TextAnchor.MiddleLeft);

        Transform Group(string id,string title,float width=464)
        {
            var page=Panel(id,new Vector2(width,388));
            FormosaUiKit.Heading(page,"03   /   選擇訓練",title,148,width-66);
            Key(page,"categories","返回分類",null,0,-133,170,54,false);
            return page;
        }
        void Illustration(Transform page,string action,string title,float x,float width)
        {
            var key=FormosaUiKit.Button(m,page,action,title,null,new Vector2(x,0),new Vector2(width,136),true);
            key.label.rectTransform.anchoredPosition=new Vector2(0,-41);
            key.label.fontSize=key.label.fontSizeMax=20;
            key.label.fontSizeMin=17;
        }
        var gross=Group("GrossMotor","桌面動作");
        m.grossPanel=gross.gameObject;
        Illustration(gross,"task:physics","推動搬運",-101,178);
        Illustration(gross,"task:tabletop","桌面滑動",101,178);
        var fine=Group("FineMotor","精細動作");
        m.finePanel=fine.gameObject;
        Illustration(fine,"task:mechanical","操作機關",-101,178);
        Illustration(fine,"task:assembly","捏取組裝",101,178);

        var hands=Group("BubbleHands","泡泡訓練",536);
        m.handPanel=hands.gameObject;
        FormosaUiKit.Label(hands,"藍色左手　橘色右手",15,new Vector2(132,131),new Vector2(206,34),FormosaUiKit.Action);
        Illustration(hands,"hand:left","左手",-164,140);
        Illustration(hands,"hand:right","右手",0,140);
        Illustration(hands,"hand:both","雙手",164,140);

        var bar=Panel("SwitchControls",new Vector2(462,96));
        m.switchBar=(RectTransform)bar;
        m.switchPause=FormosaUiKit.Button(m,bar,"pause","暫停",null,new Vector2(-144,4),new Vector2(120,54),true).label;
        Key(bar,"stop","結束",null,0,4,120,54,false);
        Key(bar,"close","收起",null,144,4,120,54,false);

        var area=Panel("BubbleArea",new Vector2(536,246));
        m.areaPanel=area.gameObject;
        m.areaTitle=FormosaUiKit.Label(area,"放置練習區",22,new Vector2(-104,83),new Vector2(266,33),FormosaUiKit.Ink);
        m.areaNote=FormosaUiKit.Label(area,"移動亮框，避開桌上物品",16,new Vector2(122,83),new Vector2(252,30),FormosaUiKit.Action);
        Key(area,"area:far","遠一點",null,-63,13,106,60,false);
        Key(area,"area:left","向左",null,-190,13,106,60,false);
        Key(area,"area:center","置中",null,-190,-66,106,60,false);
        Key(area,"area:right","向右",null,64,13,106,60,false);
        Key(area,"area:near","近一點",null,-63,-66,106,60,false);
        m.sizeLabel=FormosaUiKit.Button(m,area,"area:size","縮小",null,new Vector2(191,13),new Vector2(106,60),false).label;
        Key(area,"task:bubbles","返回",null,64,-66,106,60,false);
        Key(area,"area:start","開始訓練",null,191,-66,106,60,true);
        area.gameObject.SetActive(false);
        hands.gameObject.SetActive(false);
        var countdown=Panel("AlignPalms",new Vector2(418,218));
        m.alignPanel=countdown.gameObject;
        m.alignCue=FormosaUiKit.Label(countdown,"雙手合十，對準身體中線",21,new Vector2(0,69),new Vector2(364,32),FormosaUiKit.Ink);
        m.digit=FormosaUiKit.Label(countdown,"3",48,new Vector2(0,9),new Vector2(100,61),FormosaUiKit.Action);
        FormosaUiKit.Label(countdown,"左手　藍",18,new Vector2(-116,9),new Vector2(104,30),FormosaUiKit.Hex("1266B6"));
        FormosaUiKit.Label(countdown,"右手　橘",18,new Vector2(116,9),new Vector2(104,30),FormosaUiKit.Action);
        Key(countdown,"area:back","調整位置",null,0,-61,154,52,false);
        countdown.gameObject.SetActive(false);
        var line=GameObject.CreatePrimitive(PrimitiveType.Cube);
        line.name="Midline";
        Object.DestroyImmediate(line.GetComponent<Collider>());
        line.GetComponent<Renderer>().sharedMaterial=Mat("Midline",FormosaUiKit.Page);
        m.midline=line.transform;
        line.SetActive(false);
        var dock = Panel("TrainingControls",new Vector2(448,274));
        m.dockPanel = dock.gameObject;
        FormosaUiKit.Heading(dock,"FORMOSA MR","訓練控制",89,374);
        m.cue = FormosaUiKit.Label(dock,"",18,new Vector2(0,23),new Vector2(374,42),FormosaUiKit.Ink,TextAnchor.MiddleLeft);
        m.dockPauseLabel = FormosaUiKit.Button(m,dock,"pause","暫停",null,new Vector2(-132,-64),new Vector2(108,66),true).label;
        Key(dock,"stop","結束",null,0,-64,108,66,false);
        Key(dock,"close","收起",null,132,-64,108,66,false);
        m.tips = new Oculus.Interaction.PokeInteractor[2];
        for (int i=0; i<2; i++)
        {
            var tip = new GameObject(i==0 ? "Left index poke" : "Right index poke");
            tip.transform.SetParent(root.transform,false);
            var interactor = tip.AddComponent<Oculus.Interaction.PokeInteractor>();
            interactor.InjectAllPokeInteractor(tip.transform,.008f);
            interactor.InjectOptionalTouchReleaseThreshold(.002f);
            m.tips[i] = interactor;
            tip.SetActive(false);
        }
        m.Show("main");
        return m;
    }

    static PatientDisplay BuildDisplay(Transform head)
    {
        var root = new GameObject("PatientDisplay", typeof(RectTransform), typeof(Canvas));
        root.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        var rt = (RectTransform)root.transform;
        rt.sizeDelta = new Vector2(700, 300);
        rt.localScale = Vector3.one * 0.001f;
        rt.position = new Vector3(0, 1.25f, 0.9f);
        var d = root.AddComponent<PatientDisplay>();
        d.head = head;
        // instruction sign: cream card, ink text, orange kicker — sits at the table's far edge once calibrated
        var holder = FormosaUiKit.Rect("InstructionPanel", root.transform, Vector2.zero, new Vector2(640, 120));
        FormosaUiKit.Plate(holder,holder.sizeDelta,FormosaUiKit.PanelRadius);
        FormosaUiKit.Label(holder, "FORMOSA MR", 14, new Vector2(-226, 36), new Vector2(120, 20), FormosaUiKit.Accent, TextAnchor.MiddleLeft);
        d.instructionPanel = holder.gameObject;
        d.anchorPanel = holder;
        var stand = new GameObject("SignStand").transform;
        d.stand = stand;
        var stem = PanelGeometry.Plate(stand,new Vector2(38,144),9,13,FormosaUiKit.Card,FormosaUiKit.CardDrop);
        stem.transform.localPosition = new Vector3(0,72,6);
        var foot = PanelGeometry.Plate(stand,new Vector2(172,58),22,10,FormosaUiKit.Card,FormosaUiKit.CardDrop);
        foot.transform.localRotation = Quaternion.Euler(90,0,0);
        foot.transform.localPosition = new Vector3(0,11,0);
        var shade = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Object.DestroyImmediate(shade.GetComponent<Collider>());
        shade.transform.SetParent(stand,false);
        shade.transform.localScale = new Vector3(198,1,78);
        shade.transform.localPosition = new Vector3(0,1,0);
        shade.GetComponent<Renderer>().sharedMaterial = Mat("SignShadow",new Color(.16f,.1f,.07f,.4f));
        d.instructionText = FormosaUiKit.Label(holder, "", 38, new Vector2(0, -10), new Vector2(570, 76), FormosaUiKit.Ink);
        var pill = FormosaUiKit.Badge("StatusPill",root.transform,new Vector2(0,102),new Vector2(280,48));
        d.statusText = FormosaUiKit.Label(pill.transform, "", 16, Vector2.zero, new Vector2(230, 30), FormosaUiKit.Muted, TextAnchor.MiddleCenter, FontStyle.Normal);
        d.statusPill = pill.gameObject;
        return d;
    }
}
