using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class KC063PCMStreamMixerRewindBuilder
{
    private const string CheckRoot = "Assets/KnowledgeChecks/Checks/KC063_PCMStreamMixerRewind";
    private const string SceneDirectory = CheckRoot + "/Scenes";
    private const string ScenePath = SceneDirectory + "/KC063_PCMStreamMixerRewind.unity";

    [MenuItem("Tools/KC063/Build Or Rebuild PCM Stream Mixer Rewind Scene")]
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
            var rewindManager = new GameObject("TimeRewindManager").AddComponent<TimeRewindManager>();
            var rewindSettings = new SerializedObject(rewindManager);
            rewindSettings.FindProperty("rewindDurationSeconds").floatValue = 30f;
            rewindSettings.ApplyModifiedPropertiesWithoutUndo();
            var mixerObject = new GameObject("PCM Stream Mixer", typeof(AudioSource), typeof(PcmStreamMixerRewindController));
            var mixer = mixerObject.GetComponent<PcmStreamMixerRewindController>();
            var experimentObject = new GameObject("PCM Audio Experiment", typeof(PcmMixerAudioExperiment));
            var experiment = experimentObject.GetComponent<PcmMixerAudioExperiment>();
            experiment.Configure(mixer);
            experiment.SetClips(new[]
            {
                new PcmMixerClipEntry
                {
                    displayName = "Downstream (OGG stream)",
                    streamingAssetsRelativePath = "KC063/downstream.ogg",
                    loop = true,
                    gain = 0.55f
                }
            });
            CreateDiagnostics(mixer, experiment);
            EditorSceneManager.SaveScene(scene, ScenePath);
        }
        finally
        {
            if (previousScene.IsValid() && previousScene.isLoaded)
            {
                EditorSceneManager.SetActiveScene(previousScene);
            }

            if (!wasLoaded)
            {
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"[KC063] Built '{ScenePath}'.");
    }

    private static void CreateCamera()
    {
        var cameraObject = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
        cameraObject.tag = "MainCamera";
        var camera = cameraObject.GetComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = 5f;
        camera.backgroundColor = new Color(0.045f, 0.07f, 0.11f, 1f);
        cameraObject.transform.position = new Vector3(0f, 0f, -10f);
    }

    private static void CreateDiagnostics(PcmStreamMixerRewindController mixer, PcmMixerAudioExperiment experiment)
    {
        var canvasObject = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasObject.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280f, 720f);

        var textObject = new GameObject("PcmMixerReadout", typeof(RectTransform), typeof(Text));
        textObject.transform.SetParent(canvasObject.transform, false);
        var rect = textObject.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(28f, -28f);
        rect.sizeDelta = new Vector2(1050f, 320f);
        var text = textObject.GetComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = 25;
        text.alignment = TextAnchor.UpperLeft;
        text.color = Color.white;

        canvasObject.AddComponent<KC063PcmMixerDiagnostics>().Configure(mixer, experiment, text);
    }
}
