using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Headless entry: scripts/validate.sh  (-executeMethod SceneValidator.Validate). Exits 1 on any problem.
public static class SceneValidator
{
    public static void Validate()
    {
        int problems = 0;
        var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
        if (scenes.Length == 0) { Debug.LogError("[Validate] No scenes in Build Settings"); problems++; }

        foreach (var path in scenes)
        {
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            foreach (var root in scene.GetRootGameObjects())
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                int missing = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject);
                if (missing > 0) { Debug.LogError($"[Validate] {path}: '{t.name}' has {missing} missing script(s)"); problems++; }
            }
        }

        Debug.Log($"[Validate] {scenes.Length} scene(s), {problems} problem(s)");
        if (Application.isBatchMode) EditorApplication.Exit(problems == 0 ? 0 : 1);
    }
}
