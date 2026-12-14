using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Headless entry: scripts/scene.sh  (-executeMethod SceneBuilder.Build)
public static class SceneBuilder
{
    public const string TrainingScene = "Assets/Scenes/Training.unity";

    public static void Build()
    {
        Directory.CreateDirectory("Assets/Scenes");
        var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

        var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
        floor.name = "Floor";

        var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cube.name = "TrainingObject";
        cube.transform.position = new Vector3(0f, 1f, 2f);
        cube.transform.localScale = Vector3.one * 0.1f;
        cube.AddComponent<Rigidbody>();

        EditorSceneManager.SaveScene(scene, TrainingScene);

        XRProjectSetup.Configure();
        RehabSceneBuilder.Build();
        // MR Rehabilitation Scene is the launch scene; Training stays as a physics sandbox
        EditorBuildSettings.scenes = new[]
        {
            new EditorBuildSettingsScene(RehabSceneBuilder.ScenePath, true),
            new EditorBuildSettingsScene(TrainingScene, true),
        };
        AssetDatabase.SaveAssets();
        Debug.Log($"[SceneBuilder] Saved {TrainingScene}");
    }
}
