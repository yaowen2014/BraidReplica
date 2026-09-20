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
    private const string CannonFireClipPath = "Assets/Audios/Environments/Cannons/cannon_fire_bullet1.wav";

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
            // Small memory budget so the knowledge check still demonstrates history reclaim
            // (the old 30 second rewind window is gone; capacity is now memory-driven).
            rewindSettings.FindProperty("rewindMemoryBudgetMiB").floatValue = 2f;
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
            experiment.ConfigureCannonFireClip(AssetDatabase.LoadAssetAtPath<AudioClip>(CannonFireClipPath));
            var experimentSettings = new SerializedObject(experiment);
            experimentSettings.FindProperty("cannonSpawnIntervalSeconds").floatValue = 3f;
            experimentSettings.ApplyModifiedPropertiesWithoutUndo();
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
        rect.sizeDelta = new Vector2(1160f, 320f);
        var text = textObject.GetComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = 25;
        text.alignment = TextAnchor.UpperLeft;
        text.color = Color.white;

        canvasObject.AddComponent<KC063PcmMixerDiagnostics>().Configure(mixer, experiment, text);

        var waveformTitle = CreateText(canvasObject.transform, "CannonWaveformTitle", new Vector2(28f, -370f), new Vector2(1160f, 32f), 21, TextAnchor.UpperLeft);
        waveformTitle.text = "CANNON WAVEFORM COMPARISON — cyan: source PCM; amber: actual cannon-only PCM mixer output";
        var sourceLabel = CreateText(canvasObject.transform, "CannonSourceWaveformLabel", new Vector2(28f, -404f), new Vector2(600f, 26f), 18, TextAnchor.UpperLeft);
        sourceLabel.text = "SOURCE FILE WAVEFORM";
        var actualLabel = CreateText(canvasObject.transform, "CannonActualWaveformLabel", new Vector2(628f, -404f), new Vector2(600f, 26f), 18, TextAnchor.UpperLeft);
        actualLabel.text = "ACTUAL PLAYED WAVEFORM";
        var sourceImage = CreateWaveformImage(canvasObject.transform, "CannonSourceWaveform", new Vector2(28f, -432f));
        var actualImage = CreateWaveformImage(canvasObject.transform, "CannonActualWaveform", new Vector2(628f, -432f));
        var status = CreateText(canvasObject.transform, "CannonWaveformStatus", new Vector2(28f, -560f), new Vector2(1160f, 28f), 17, TextAnchor.UpperLeft);
        status.color = new Color(0.75f, 0.85f, 0.92f, 1f);
        canvasObject.AddComponent<KC063CannonWaveformDisplay>().Configure(experiment, mixer, sourceImage, actualImage, status);
    }

    private static RawImage CreateWaveformImage(Transform parent, string name, Vector2 anchoredPosition)
    {
        var gameObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
        gameObject.transform.SetParent(parent, false);
        var rect = gameObject.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = anchoredPosition;
        rect.sizeDelta = new Vector2(560f, 112f);
        return gameObject.GetComponent<RawImage>();
    }

    private static Text CreateText(Transform parent, string name, Vector2 anchoredPosition, Vector2 size, int fontSize, TextAnchor alignment)
    {
        var gameObject = new GameObject(name, typeof(RectTransform), typeof(Text));
        gameObject.transform.SetParent(parent, false);
        var rect = gameObject.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = anchoredPosition;
        rect.sizeDelta = size;
        var text = gameObject.GetComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = fontSize;
        text.alignment = alignment;
        text.color = Color.white;
        return text;
    }
}
