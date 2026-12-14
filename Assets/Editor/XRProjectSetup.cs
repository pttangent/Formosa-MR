using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEditor.XR.OpenXR.Features;
using UnityEngine;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;

// Headless entry: scripts/scene.sh XRProjectSetup.Configure  (also run by SceneBuilder.Build)
// Quest 3 OpenXR loader + Meta features, hand tracking, passthrough, LAN server permission.
public static class XRProjectSetup
{
    static readonly string[] AndroidFeatures =
    {
        "Meta Quest Support", "Meta XR Feature", "Hand Tracking Subsystem", "Meta Hand Tracking Aim",
        "Oculus Touch Controller Profile", "Meta Quest Touch Plus Controller Profile",
    };

    public static void Configure()
    {
        // XR loader (Android)
        var perTarget = XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Android);
        if (perTarget == null)
        {
            EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.k_SettingsKey, out XRGeneralSettingsPerBuildTarget buildTargetSettings);
            if (buildTargetSettings == null)
            {
                buildTargetSettings = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                AssetDatabase.CreateAsset(buildTargetSettings, "Assets/XR/XRGeneralSettingsPerBuildTarget.asset");
                EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, buildTargetSettings, true);
            }
            if (!buildTargetSettings.HasSettingsForBuildTarget(BuildTargetGroup.Android)) buildTargetSettings.CreateDefaultSettingsForBuildTarget(BuildTargetGroup.Android);
            if (!buildTargetSettings.HasManagerSettingsForBuildTarget(BuildTargetGroup.Android)) buildTargetSettings.CreateDefaultManagerSettingsForBuildTarget(BuildTargetGroup.Android);
            perTarget = buildTargetSettings.SettingsForBuildTarget(BuildTargetGroup.Android);
        }
        perTarget.InitManagerOnStart = true;
        var manager = perTarget.AssignedSettings;
        if (!manager.activeLoaders.Any(l => l is OpenXRLoader))
            XRPackageMetadataStore.AssignLoader(manager, typeof(OpenXRLoader).FullName, BuildTargetGroup.Android);
        EditorUtility.SetDirty(manager);

        // OpenXR features
        var settings = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
        foreach (var f in settings.GetFeatures())
        {
            var attr = f.GetType().GetCustomAttribute<OpenXRFeatureAttribute>();
            if (attr != null && AndroidFeatures.Contains(attr.UiName) && !f.enabled) { f.enabled = true; EditorUtility.SetDirty(f); }
        }
        EditorUtility.SetDirty(settings);

        // Meta project config: hands + passthrough
        var cfg = OVRProjectConfig.CachedProjectConfig;
        cfg.handTrackingSupport = OVRProjectConfig.HandTrackingSupport.ControllersAndHands;
        cfg.insightPassthroughSupport = OVRProjectConfig.FeatureSupport.Required;
        cfg.sceneSupport = OVRProjectConfig.FeatureSupport.Supported;      // MRUK tables + depth API (USE_SCENE)
        // MR launch: show the real room (contextual passthrough) while loading instead of a black void
        cfg.systemLoadingScreenBackground = OVRProjectConfig.SystemLoadingScreenBackground.ContextualPassthrough;
        cfg.anchorSupport = OVRProjectConfig.AnchorSupport.Enabled;
        OVRProjectConfig.CommitProjectConfig(cfg);

        // the headset hosts the control web server
        PlayerSettings.Android.forceInternetPermission = true;
        // no Unity logo on a black screen before the MR scene
        PlayerSettings.SplashScreen.show = false;
        PlayerSettings.SplashScreen.showUnityLogo = false;
        AssetDatabase.SaveAssets();

        var enabled = settings.GetFeatures().Where(f => f.enabled).Select(f => f.GetType().GetCustomAttribute<OpenXRFeatureAttribute>()?.UiName ?? f.GetType().Name);
        Debug.Log($"[XRProjectSetup] Android loaders: {string.Join(", ", manager.activeLoaders.Select(l => l.GetType().Name))}; OpenXR features: {string.Join(", ", enabled)}");
    }
}
