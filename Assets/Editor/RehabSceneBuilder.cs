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
        var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        var root = new GameObject("StartMenu", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        root.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        var rt = (RectTransform)root.transform;
        rt.sizeDelta = new Vector2(400, 300);
        rt.localScale = Vector3.one * 0.001f;   // 1 px = 1 mm: buttons are finger-sized
        rt.position = new Vector3(0, 1.1f, 0.42f);
        var m = root.AddComponent<StartMenu>();
        m.head = head; m.scene = ctrl; m.host = host;

        Text MakeText(Transform parent, string text, int size, Vector2 pos, Vector2 box, Color c)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(Text));
            var r = (RectTransform)go.transform; r.SetParent(parent, false); r.anchoredPosition = pos; r.sizeDelta = box;
            var t = go.GetComponent<Text>(); t.font = font; t.fontSize = size; t.alignment = TextAnchor.MiddleCenter; t.color = c; t.text = text;
            t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }
        GameObject Panel(string name, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            var r = (RectTransform)go.transform; r.SetParent(root.transform, false); r.sizeDelta = size;
            go.GetComponent<Image>().color = new Color(0.1f, 0.13f, 0.15f, 0.88f);
            return go;
        }
        StartMenu.Button Button(GameObject panel, string action, string label, Vector2 pos, Vector2 size, int fontSize = 22)
        {
            var go = new GameObject("Btn_" + action, typeof(RectTransform), typeof(Image));
            var r = (RectTransform)go.transform; r.SetParent(panel.transform, false); r.anchoredPosition = pos; r.sizeDelta = size;
            var img = go.GetComponent<Image>(); img.color = m.idle;
            var b = new StartMenu.Button { action = action, rect = r, image = img, label = MakeText(go.transform, label, fontSize, Vector2.zero, size, Color.white) };
            m.buttons.Add(b);
            return b;
        }
        var white = Color.white; var dim = new Color(1, 1, 1, 0.7f);

        var main = Panel("MainPanel", new Vector2(360, 230)); m.mainPanel = main;
        MakeText(main.transform, "Formosa MR 復健", 22, new Vector2(0, 88), new Vector2(340, 30), white);
        Button(main, "local", "直接開始", new Vector2(-88, 5), new Vector2(160, 100), 26);
        Button(main, "connect", "連結治療師", new Vector2(88, 5), new Vector2(160, 100), 26);
        MakeText(main.transform, "用食指輕觸按鈕", 16, new Vector2(0, -85), new Vector2(340, 24), dim);

        var connect = Panel("ConnectPanel", new Vector2(360, 230)); m.connectPanel = connect;
        MakeText(connect.transform, "連結治療師", 22, new Vector2(0, 88), new Vector2(340, 30), white);
        m.connectStatus = MakeText(connect.transform, "", 18, new Vector2(0, 25), new Vector2(330, 90), white);
        Button(connect, "rescan", "重新掃描", new Vector2(-80, -70), new Vector2(140, 60));
        Button(connect, "cancel", "返回", new Vector2(80, -70), new Vector2(140, 60));

        var local = Panel("LocalPanel", new Vector2(390, 280)); m.localPanel = local;
        m.localStatus = MakeText(local.transform, "", 17, new Vector2(0, 112), new Vector2(370, 30), white);
        Button(local, "cal_auto", "自動找桌面", new Vector2(-125, 55), new Vector2(115, 60), 18);
        Button(local, "cal_hands", "手掌校準", new Vector2(0, 55), new Vector2(115, 60), 18);
        Button(local, "cal_ok", "確認桌面", new Vector2(125, 55), new Vector2(115, 60), 18);
        Button(local, "touch", "碰觸目標", new Vector2(-125, -15), new Vector2(115, 60), 18);
        Button(local, "bubbles", "自適應泡泡", new Vector2(0, -15), new Vector2(115, 60), 18);
        m.localPauseLabel = Button(local, "pause", "暫停", new Vector2(125, -15), new Vector2(115, 60), 18).label;
        Button(local, "stop", "結束訓練", new Vector2(-65, -90), new Vector2(115, 55), 18);
        Button(local, "menu", "回主選單", new Vector2(65, -90), new Vector2(115, 55), 18);
        return m;
    }

    static PatientDisplay BuildDisplay(Transform head)
    {
        var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        var root = new GameObject("PatientDisplay", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        root.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        var rt = (RectTransform)root.transform;
        rt.sizeDelta = new Vector2(700, 700);
        rt.localScale = Vector3.one * 0.001f;   // 1 px = 1 mm
        rt.position = new Vector3(0, 1.25f, 0.9f);

        Text MakeText(Transform parent, string name, int size, Vector2 pos, Vector2 box, TextAnchor align)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            var r = (RectTransform)go.transform; r.SetParent(parent, false); r.anchoredPosition = pos; r.sizeDelta = box;
            var t = go.GetComponent<Text>(); t.font = font; t.fontSize = size; t.alignment = align; t.color = Color.white;
            t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }
        GameObject Panel(string name, Vector2 pos, Vector2 size, Color bg)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            var r = (RectTransform)go.transform; r.SetParent(root.transform, false); r.anchoredPosition = pos; r.sizeDelta = size;
            go.GetComponent<Image>().color = bg;
            return go;
        }

        var d = root.AddComponent<PatientDisplay>();
        d.head = head;
        var inst = Panel("InstructionPanel", new Vector2(0, 260), new Vector2(680, 120), new Color(0.12f, 0.16f, 0.18f, 0.85f));
        d.instructionPanel = inst;
        d.instructionText = MakeText(inst.transform, "InstructionText", 44, Vector2.zero, new Vector2(650, 110), TextAnchor.MiddleCenter);

        d.statusText = MakeText(root.transform, "StatusText", 20, new Vector2(0, -330), new Vector2(600, 30), TextAnchor.MiddleCenter);
        d.statusText.color = new Color(1, 1, 1, 0.7f);
        return d;
    }
}
