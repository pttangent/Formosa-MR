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
        ovr.isInsightPassthroughEnabled = true;
        SetBool(ovr, "requestScenePermissionOnStartup", true);   // scene model + depth for table detection
        rig.AddComponent<OVRPassthroughLayer>();
        var centerEye = rig.transform.Find("TrackingSpace/CenterEyeAnchor");
        var cam = centerEye.GetComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0, 0, 0, 0);   // transparent so passthrough shows
        cam.nearClipPlane = 0.05f;

        var handSource = rig.AddComponent<OvrHandSource>();
        var handPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CorePkg + "OVRHandPrefab.prefab");
        foreach (var left in new[] { true, false })
        {
            var anchor = rig.transform.Find(left ? "TrackingSpace/LeftHandAnchor" : "TrackingSpace/RightHandAnchor");
            var hand = (GameObject)PrefabUtility.InstantiatePrefab(handPrefab, anchor);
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
        var surfaceMat = Mat("TableSurface", new Color(0.12f, 0.44f, 0.41f, 0.28f), true);
        var edgeMat = Mat("TableEdge", new Color(0.12f, 0.44f, 0.41f, 0.9f), false);
        var objMats = new[] { Mat("ObjectA", new Color(0.93f, 0.55f, 0.24f, 1), false), Mat("ObjectB", new Color(0.29f, 0.56f, 0.85f, 1), false), Mat("ObjectC", new Color(0.55f, 0.76f, 0.29f, 1), false) };
        var targetIdle = Mat("TargetIdle", new Color(1f, 0.82f, 0.2f, 0.85f), true);
        var targetHit = Mat("TargetHit", new Color(0.3f, 0.9f, 0.5f, 0.95f), true);
        var bubbleMat = Mat("Bubble", new Color(0.62f, 0.86f, 1f, 0.35f), true);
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
        var bubbleGame = rehab.AddComponent<BubbleGame>();
        bubbleGame.table = table; bubbleGame.bubbleMaterial = bubbleMat; bubbleGame.popMaterial = popMat;
        ctrl.bubbles = bubbleGame;
        var host = rehab.AddComponent<SessionHost>();
        host.scene = ctrl; host.display = display; host.previewCamera = preview;

        // --- start menu: 直接開始 / 連結治療師 (fingertip buttons)
        BuildStartMenu(centerEye, ctrl, host);

        // --- feedback: success rings, sounds, fingertip shadows on the table
        var fx = new GameObject("Feedback").AddComponent<Formosa.MR.Labs.Fx>();
        fx.solid = Mat("LabSolid", Color.white, false);
        fx.glow = Mat("LabGlow", new Color(1, 1, 1, 0.85f), true);
        fx.table = table;
        ctrl.fx = fx;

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

    static Material Mat(string name, Color c, bool transparent)
    {
        var path = $"{MatDir}/{name}.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null) { mat = new Material(Shader.Find("Universal Render Pipeline/Unlit")); AssetDatabase.CreateAsset(mat, path); }
        mat.shader = Shader.Find(transparent ? "Universal Render Pipeline/Unlit" : "Universal Render Pipeline/Lit");
        mat.SetColor("_BaseColor", c);
        if (transparent)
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
        var root = new GameObject("StartMenu", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        root.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        var rt = (RectTransform)root.transform;
        rt.sizeDelta = new Vector2(440, 360);
        rt.localScale = Vector3.one * 0.001f;   // 1 px = 1 mm: buttons are fingertip-sized (≥ 60 mm wide)
        rt.position = new Vector3(0, 1.1f, 0.42f);
        var m = root.AddComponent<StartMenu>();
        m.head = head; m.scene = ctrl; m.host = host;

        Transform Panel(string name, Vector2 size)
        {
            var holder = FormosaUiKit.Rect(name, root.transform, Vector2.zero, size);
            FormosaUiKit.LipCard("Card", holder, Vector2.zero, size, FormosaUiKit.Page, 28, 8);
            return holder;
        }

        // --- main: two big choices
        var main = Panel("MainPanel", new Vector2(400, 260)); m.mainPanel = main.gameObject;
        FormosaUiKit.Heading(main, "FORMOSA MR", "手部復健訓練", 90, 350);
        FormosaUiKit.Button(m, main, "local", "直接開始", "自己練習・調試", new Vector2(-92, -10), new Vector2(170, 110), true, 24);
        FormosaUiKit.Button(m, main, "connect", "連結治療師", "掃描治療師的 QR", new Vector2(92, -10), new Vector2(170, 110), false, 24);
        FormosaUiKit.Label(main, "伸出食指，輕輕點一下按鈕", 13, new Vector2(0, -100), new Vector2(350, 20), FormosaUiKit.Muted, TextAnchor.MiddleCenter, FontStyle.Normal);

        // --- connect: scanning status
        var connect = Panel("ConnectPanel", new Vector2(400, 260)); m.connectPanel = connect.gameObject;
        FormosaUiKit.Heading(connect, "CONNECT", "連結治療師", 90, 350);
        var statusCard = FormosaUiKit.Box("Status", connect, new Vector2(0, 8), new Vector2(350, 84), FormosaUiKit.Card, 18);
        m.connectStatus = FormosaUiKit.Label(statusCard.transform, "", 16, Vector2.zero, new Vector2(330, 76), FormosaUiKit.Ink, TextAnchor.MiddleCenter, FontStyle.Normal);
        FormosaUiKit.Button(m, connect, "rescan", "重新掃描", null, new Vector2(-88, -82), new Vector2(160, 56), true);
        FormosaUiKit.Button(m, connect, "cancel", "返回", null, new Vector2(88, -82), new Vector2(160, 56), false);

        // --- local: table + five levels + session controls (docks at the table's left edge while training)
        var local = Panel("LocalPanel", new Vector2(420, 350)); m.localPanel = local.gameObject;
        FormosaUiKit.Label(local, "自己練習", 12, new Vector2(0, 156), new Vector2(380, 18), FormosaUiKit.Accent, TextAnchor.MiddleLeft);
        m.localStatus = FormosaUiKit.Label(local, "", 16, new Vector2(0, 134), new Vector2(380, 24), FormosaUiKit.Ink, TextAnchor.MiddleLeft);
        FormosaUiKit.Label(local, "桌面", 12, new Vector2(0, 106), new Vector2(380, 18), FormosaUiKit.Muted, TextAnchor.MiddleLeft, FontStyle.Normal);
        FormosaUiKit.Button(m, local, "cal_auto", "自動找桌面", null, new Vector2(-128, 76), new Vector2(118, 46), false, 16);
        FormosaUiKit.Button(m, local, "cal_hands", "手掌校準", null, new Vector2(0, 76), new Vector2(118, 46), false, 16);
        FormosaUiKit.Button(m, local, "cal_ok", "確認桌面", null, new Vector2(128, 76), new Vector2(118, 46), false, 16);
        FormosaUiKit.Label(local, "關卡", 12, new Vector2(0, 42), new Vector2(380, 18), FormosaUiKit.Muted, TextAnchor.MiddleLeft, FontStyle.Normal);
        FormosaUiKit.Button(m, local, "task:physics", "推動搬運", "Hand Physics", new Vector2(-128, 4), new Vector2(118, 62), true, 18);
        FormosaUiKit.Button(m, local, "task:mechanical", "按鈕旋鈕", "Mechanical", new Vector2(0, 4), new Vector2(118, 62), true, 18);
        FormosaUiKit.Button(m, local, "task:assembly", "捏取組裝", "Assembly", new Vector2(128, 4), new Vector2(118, 62), true, 18);
        FormosaUiKit.Button(m, local, "task:tabletop", "桌面滑動", "Tabletop", new Vector2(-64, -70), new Vector2(118, 62), true, 18);
        FormosaUiKit.Button(m, local, "task:bubbles", "自適應泡泡", "Bubble Lab", new Vector2(64, -70), new Vector2(118, 62), true, 18);
        m.localPauseLabel = FormosaUiKit.Button(m, local, "pause", "暫停", null, new Vector2(-128, -138), new Vector2(118, 44), false, 16).label;
        FormosaUiKit.Button(m, local, "stop", "結束訓練", null, new Vector2(0, -138), new Vector2(118, 44), false, 16);
        FormosaUiKit.Button(m, local, "menu", "主選單", null, new Vector2(128, -138), new Vector2(118, 44), false, 16);
        return m;
    }

    static PatientDisplay BuildDisplay(Transform head)
    {
        var root = new GameObject("PatientDisplay", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        root.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        var rt = (RectTransform)root.transform;
        rt.sizeDelta = new Vector2(700, 300);
        rt.localScale = Vector3.one * 0.001f;
        rt.position = new Vector3(0, 1.25f, 0.9f);
        var d = root.AddComponent<PatientDisplay>();
        d.head = head;
        // instruction sign: cream card, ink text, orange kicker — sits at the table's far edge once calibrated
        var holder = FormosaUiKit.Rect("InstructionPanel", root.transform, Vector2.zero, new Vector2(640, 120));
        FormosaUiKit.LipCard("Card", holder, Vector2.zero, new Vector2(640, 120), FormosaUiKit.Page, 30, 8);
        FormosaUiKit.Label(holder, "FORMOSA MR", 14, new Vector2(-250, 40), new Vector2(120, 20), FormosaUiKit.Accent, TextAnchor.MiddleLeft);
        d.instructionPanel = holder.gameObject;
        d.anchorPanel = holder;
        d.instructionText = FormosaUiKit.Label(holder, "", 38, new Vector2(0, -6), new Vector2(600, 90), FormosaUiKit.Ink);
        var pill = FormosaUiKit.Box("StatusPill", root.transform, new Vector2(0, 92), new Vector2(240, 34), FormosaUiKit.Chip, 17);
        d.statusText = FormosaUiKit.Label(pill.transform, "", 16, Vector2.zero, new Vector2(230, 30), FormosaUiKit.Muted, TextAnchor.MiddleCenter, FontStyle.Normal);
        d.statusPill = pill.gameObject;
        return d;
    }
}
