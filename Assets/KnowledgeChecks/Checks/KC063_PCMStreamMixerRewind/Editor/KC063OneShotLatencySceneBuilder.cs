using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Builds the standalone KC063 one-shot latency scene: one camera plus the probe. Deliberately
/// separate from the PCM Stream Mixer Rewind scene so nothing else (BGM, rewind rig) is playing
/// while the perceived delay is judged.
/// </summary>
public static class KC063OneShotLatencySceneBuilder
{
    private const string CheckRoot = "Assets/KnowledgeChecks/Checks/KC063_PCMStreamMixerRewind";
    private const string SceneDirectory = CheckRoot + "/Scenes";
    private const string ScenePath = SceneDirectory + "/KC063_OneShotLatency.unity";
    private const string CannonFireClipPath = "Assets/Audios/Environments/Cannons/cannon_fire_monstar1.wav";

    [MenuItem("Tools/KC063/Build Or Rebuild One-Shot Latency Scene")]
    public static void BuildOrRebuild()
    {
        Directory.CreateDirectory(SceneDirectory);
        var previousScene = SceneManager.GetActiveScene();
        var scene = SceneManager.GetSceneByPath(ScenePath);
        var wasLoaded = scene.isLoaded;
        if (!wasLoaded)
        {
            scene = File.Exists(ScenePath)
                ? EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive)
                : EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        }

        try
        {
            EditorSceneManager.SetActiveScene(scene);
            foreach (var root in scene.GetRootGameObjects())
            {
                Object.DestroyImmediate(root);
            }

            CreateCamera();
            var probeObject = new GameObject("One-Shot Latency Probe");
            var probe = probeObject.AddComponent<KC063OneShotLatencyProbe>();
            probe.Configure(AssetDatabase.LoadAssetAtPath<AudioClip>(CannonFireClipPath), true);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.Refresh();
            Debug.Log($"[KC063] One-shot latency scene ready: {ScenePath}");
        }
        finally
        {
            // Leave the editor exactly as it was: the built scene is on disk, not left loaded.
            if (previousScene.IsValid() && previousScene.isLoaded && previousScene != scene)
            {
                EditorSceneManager.SetActiveScene(previousScene);
            }

            if (!wasLoaded && scene.isLoaded)
            {
                EditorSceneManager.CloseScene(scene, true);
            }
        }
    }

    private static void CreateCamera()
    {
        // The AudioListener is not optional: without it Unity renders the scene silently and neither
        // the PCM stream nor the native control can be heard (every other KC builder does the same).
        var cameraObject = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
        cameraObject.tag = "MainCamera";
        var camera = cameraObject.GetComponent<Camera>();
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.06f, 0.07f, 0.09f);
        camera.orthographic = true;
        camera.orthographicSize = 5f;
        cameraObject.transform.position = new Vector3(0f, 0f, -10f);
    }
}
