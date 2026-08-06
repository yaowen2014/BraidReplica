using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class KC048SpatialAudioDistanceAttenuationBuilder
{
    private const string CheckRoot = "Assets/KnowledgeChecks/Checks/KC048_SpatialAudioDistanceAttenuation";
    private const string SceneDirectory = CheckRoot + "/Scenes";
    private const string ScenePath = SceneDirectory + "/KC048_SpatialAudioDistanceAttenuation.unity";
    private const string PlayerPrefabPath = "Assets/Common/Prefabs/Characters/Player.prefab";
    private const string CannonClipPath = "Assets/Audios/Environments/Cannons/cannon_fire_bullet1.wav";

    [MenuItem("Tools/KC048/Build Or Rebuild Spatial Audio Distance Attenuation Scene")]
    public static void BuildOrRebuild()
    {
        Directory.CreateDirectory(SceneDirectory);
        var previousActiveScene = SceneManager.GetActiveScene();
        var scene = SceneManager.GetSceneByPath(ScenePath);
        var wasAlreadyLoaded = scene.isLoaded;
        if (!wasAlreadyLoaded)
        {
            scene = File.Exists(ScenePath)
                ? EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive)
                : EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        }

        try
        {
            EditorSceneManager.SetActiveScene(scene);
            if (string.IsNullOrEmpty(scene.path))
            {
                scene.name = "KC048_SpatialAudioDistanceAttenuation";
            }

            ClearScene(scene);
            var player = CreatePlayer();
            CreateMainCamera(player.transform);
            CreateGround();
            var emitter = CreateDistantCannonFireEmitter(out var profileBinding);
            CreateWorldLabel(emitter.transform.position + Vector3.up * 1.5f, "CANNON FIRE EMITTER");
            CreateDebugUi(player.transform, emitter, profileBinding);
            EditorSceneManager.SaveScene(scene, ScenePath);
        }
        finally
        {
            if (previousActiveScene.IsValid() && previousActiveScene.isLoaded)
            {
                EditorSceneManager.SetActiveScene(previousActiveScene);
            }

            if (!wasAlreadyLoaded)
            {
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"[KC048] Built '{ScenePath}'.");
    }

    private static void ClearScene(Scene scene)
    {
        foreach (var root in scene.GetRootGameObjects())
        {
            Object.DestroyImmediate(root);
        }
    }

    private static GameObject CreatePlayer()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
        if (prefab == null)
        {
            throw new FileNotFoundException($"Missing Player prefab: {PlayerPrefabPath}");
        }

        var player = PrefabUtility.InstantiatePrefab(prefab) as GameObject;
        player.name = "Player";
        player.transform.position = new Vector3(-20f, -1.4f, 0f);
        return player;
    }

    private static void CreateMainCamera(Transform player)
    {
        var cameraObject = new GameObject("Main Camera");
        cameraObject.tag = "MainCamera";
        cameraObject.transform.position = new Vector3(player.position.x, 0f, -10f);

        var camera = cameraObject.AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = 5f;
        camera.backgroundColor = new Color(0.08f, 0.11f, 0.16f, 1f);
        cameraObject.AddComponent<AudioListener>();
        var follow = cameraObject.AddComponent<SpatialAudioDemoCameraFollow>();
        follow.Configure(player, 0f, -10f);
    }

    private static void CreateGround()
    {
        var ground = new GameObject("Ground");
        ground.transform.position = new Vector3(0f, -2.5f, 0f);
        var collider = ground.AddComponent<BoxCollider2D>();
        collider.size = new Vector2(100f, 1f);
    }

    private static AudioSource CreateDistantCannonFireEmitter(out SfxSpatialProfileBinding profileBinding)
    {
        var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(CannonClipPath);
        if (clip == null)
        {
            throw new FileNotFoundException($"Missing cannon fire clip: {CannonClipPath}");
        }

        var emitter = new GameObject("DistantCannonFireEmitter");
        emitter.transform.position = new Vector3(20f, -1.4f, 0f);
        var audioSource = emitter.AddComponent<AudioSource>();
        audioSource.clip = clip;
        audioSource.loop = true;
        audioSource.playOnAwake = true;
        profileBinding = emitter.AddComponent<SfxSpatialProfileBinding>();
        profileBinding.ApplyProfile();
        return audioSource;
    }

    private static void CreateWorldLabel(Vector3 position, string label)
    {
        var labelObject = new GameObject("EmitterLabel", typeof(TextMesh));
        labelObject.transform.position = position;
        var textMesh = labelObject.GetComponent<TextMesh>();
        textMesh.text = label;
        textMesh.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        textMesh.characterSize = 0.12f;
        textMesh.fontSize = 48;
        textMesh.anchor = TextAnchor.MiddleCenter;
        textMesh.color = new Color(1f, 0.75f, 0.25f, 1f);
    }

    private static void CreateDebugUi(
        Transform player,
        AudioSource emitter,
        SfxSpatialProfileBinding profileBinding)
    {
        var canvasObject = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        var canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280f, 720f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

        var textObject = new GameObject("SpatialAudioReadout", typeof(RectTransform), typeof(Text));
        textObject.transform.SetParent(canvasObject.transform, false);
        var rect = textObject.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(24f, -24f);
        rect.sizeDelta = new Vector2(720f, 220f);

        var text = textObject.GetComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = 24;
        text.alignment = TextAnchor.UpperLeft;
        text.color = Color.white;

        var debugUi = canvasObject.AddComponent<SpatialAudioDistanceDebugUI>();
        debugUi.Configure(player, emitter, profileBinding, text);
    }
}
