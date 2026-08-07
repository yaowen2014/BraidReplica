using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class KC049SelectionBaseScenePickingBuilder
{
    private const string CheckRoot = "Assets/KnowledgeChecks/Checks/KC049_SelectionBaseScenePicking";
    private const string SceneDirectory = CheckRoot + "/Scenes";
    private const string ScenePath = SceneDirectory + "/KC049_SelectionBaseScenePicking.unity";
    private const string EnvironmentPrefabDirectory = "Assets/Common/Prefabs/Environment";
    private const string DevicePrefabDirectory = "Assets/Common/Prefabs/Devices";
    private const string LadderPrefabPath = EnvironmentPrefabDirectory + "/Ladder.prefab";
    private const string FencePrefabPath = EnvironmentPrefabDirectory + "/Fence.prefab";
    private const string WideFencePrefabPath = EnvironmentPrefabDirectory + "/WideFence.prefab";
    private const string OneWayPlatformPrefabPath = EnvironmentPrefabDirectory + "/OneWayPlatform.prefab";
    private const string HorizontalPlatformPrefabPath = EnvironmentPrefabDirectory + "/SolidMovingPlatform.prefab";
    private const string VerticalPlatformPrefabPath = EnvironmentPrefabDirectory + "/SolidMovingPlatform_Vertical.prefab";
    private const string LeverPrefabPath = DevicePrefabDirectory + "/LeverSwitch.prefab";
    private const string OneShotLeverPrefabPath = DevicePrefabDirectory + "/LeverSwitch_OneShot.prefab";
    private const string OneWayPlatformAtlasPath = "Assets/Images/Environment/OneWayPlatforms/OnewayPlatformSprite.png";

    private static readonly string[] RequiredRoots =
    {
        "Control_CompositeWithoutSelectionBase", "Ladder_Tall_SelectionBase", "Fence_Wide_SelectionBase",
        "WideFence_SelectionBase", "OneWayPlatform_Wide_SelectionBase", "SolidMovingPlatform_Horizontal_SelectionBase",
        "SolidMovingPlatform_Vertical_SelectionBase", "Lever_Toggle_SelectionBase", "Lever_OneShot_SelectionBase"
    };

    [MenuItem("Tools/KC049/Build Or Rebuild SelectionBase Scene")]
    public static void BuildOrRebuild()
    {
        Directory.CreateDirectory(SceneDirectory);
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        scene.name = "KC049_SelectionBaseScenePicking";
        CreateCamera();
        CreateGuide();
        CreateControlComposite();
        CreateExamples();
        EditorSceneManager.SaveScene(scene, ScenePath);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        ValidateSelectionBaseScene();
    }

    [MenuItem("Tools/KC049/Validate SelectionBase Scene")]
    public static void ValidateSelectionBaseScene()
    {
        var errors = new List<string>();
        ValidateTargetType<VariableHeightLadder>(errors);
        ValidateTargetType<VariableWidthFence>(errors);
        ValidateTargetType<VariableWidthWideFence>(errors);
        ValidateTargetType<VariableWidthOneWayPlatform>(errors);
        ValidateTargetType<SolidMovingPlatform>(errors);
        ValidateTargetType<LeverSwitch2D>(errors);

        var setup = EditorSceneManager.GetSceneManagerSetup();
        var shouldRestoreSetup = setup != null && setup.Length > 0;
        var scene = SceneManager.GetSceneByPath(ScenePath);
        var openedForValidation = !scene.isLoaded;
        if (openedForValidation)
        {
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
        }
        try
        {
            var roots = scene.GetRootGameObjects();
            foreach (var rootName in RequiredRoots)
            {
                if (!roots.Any(root => root.name == rootName))
                {
                    errors.Add($"Missing expected root '{rootName}'.");
                }
            }

            ValidateRoot<VariableHeightLadder>(roots, "Ladder_Tall_SelectionBase", errors);
            ValidateRoot<VariableWidthFence>(roots, "Fence_Wide_SelectionBase", errors);
            ValidateRoot<VariableWidthWideFence>(roots, "WideFence_SelectionBase", errors);
            ValidateRoot<VariableWidthOneWayPlatform>(roots, "OneWayPlatform_Wide_SelectionBase", errors);
            ValidateRoot<SolidMovingPlatform>(roots, "SolidMovingPlatform_Horizontal_SelectionBase", errors);
            ValidateRoot<SolidMovingPlatform>(roots, "SolidMovingPlatform_Vertical_SelectionBase", errors);
            ValidateRoot<LeverSwitch2D>(roots, "Lever_Toggle_SelectionBase", errors);
            ValidateRoot<LeverSwitch2D>(roots, "Lever_OneShot_SelectionBase", errors);
            ValidateRootBoxSelection(roots, "Ladder_Tall_SelectionBase", errors);
            ValidateRootBoxSelection(roots, "Fence_Wide_SelectionBase", errors);
            ValidateRootBoxSelection(roots, "WideFence_SelectionBase", errors);
            ValidateRootBoxSelection(roots, "OneWayPlatform_Wide_SelectionBase", errors);
            ValidateRootBoxSelection(roots, "SolidMovingPlatform_Horizontal_SelectionBase", errors);
            ValidateRootBoxSelection(roots, "SolidMovingPlatform_Vertical_SelectionBase", errors);
            ValidateRootBoxSelection(roots, "Lever_Toggle_SelectionBase", errors);
            ValidateRootBoxSelection(roots, "Lever_OneShot_SelectionBase", errors);
        }
        finally
        {
            if (openedForValidation)
            {
                EditorSceneManager.CloseScene(scene, true);
                if (shouldRestoreSetup)
                {
                    EditorSceneManager.RestoreSceneManagerSetup(setup);
                }
            }
        }

        if (errors.Count == 0)
        {
            Debug.Log("[KC049] Validation passed: SelectionBase targets, root box selection and teaching scene are complete.");
        }
        else
        {
            Debug.LogError("[KC049] Validation failed:\n" + string.Join("\n", errors));
        }
    }

    private static void CreateCamera()
    {
        var cameraObject = new GameObject("Main Camera") { tag = "MainCamera" };
        cameraObject.transform.position = new Vector3(0f, 0f, -10f);
        var camera = cameraObject.AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = 11f;
        camera.backgroundColor = new Color(0.12f, 0.14f, 0.18f, 1f);
        cameraObject.AddComponent<AudioListener>();
    }

    private static void CreateGuide()
    {
        var guide = new GameObject("_Guide").transform;
        CreateLabel(guide, "SelectionBase Knowledge Check", new Vector3(-18f, 10f, 0f), 0.18f, Color.white);
        CreateLabel(guide, "Click a child visual or collider, then inspect the selected hierarchy root.", new Vector3(-18f, 9.42f, 0f), 0.1f, new Color(0.85f, 0.9f, 1f));
        CreateLabel(guide, "CONTROL: No SelectionBase", new Vector3(-18f, 8.2f, 0f), 0.15f, new Color(1f, 0.7f, 0.35f));
        CreateLabel(guide, "ControlRoot (no SelectionBase) -> click the child shown below", new Vector3(-17.2f, 7.48f, 0f), 0.1f, new Color(1f, 0.8f, 0.5f));
        CreateLabel(guide, "TARGETS: component roots use SelectionBase", new Vector3(-18f, 3.7f, 0f), 0.15f, new Color(0.45f, 1f, 0.65f));
        CreateLabel(guide, "Target roots: Ladder | Fence | WideFence | One-way Platform", new Vector3(-17.2f, 3.08f, 0f), 0.1f, new Color(0.75f, 1f, 0.82f));
        CreateLabel(guide, "Moving Platform (horizontal / vertical) | Lever (Toggle / One Shot)", new Vector3(-17.2f, 2.56f, 0f), 0.1f, new Color(0.75f, 1f, 0.82f));
        CreateLabel(guide, "Root Box Select: enable it from the Scene View Overlays menu.", new Vector3(-18f, 1.78f, 0f), 0.12f, new Color(0.5f, 0.78f, 1f));
        CreateLabel(guide, "Then drag around any target: click uses SelectionBase; drag selects the component root.", new Vector3(-17.2f, 1.22f, 0f), 0.1f, new Color(0.7f, 0.86f, 1f));
    }

    private static void CreateControlComposite()
    {
        var root = new GameObject("Control_CompositeWithoutSelectionBase");
        root.transform.position = new Vector3(-14f, 5.8f, 0f);
        CreateLabel(root.transform, "Control_ClickableChild", new Vector3(0f, -0.65f, 0f), 0.1f, new Color(1f, 0.75f, 0.45f));
        var child = new GameObject("Control_ClickableChild");
        child.transform.SetParent(root.transform, false);
        child.AddComponent<SpriteRenderer>().sprite = LoadFirstSprite(OneWayPlatformAtlasPath);
        child.AddComponent<BoxCollider2D>().size = new Vector2(3.5f, 0.75f);
    }

    private static void CreateExamples()
    {
        var ladder = Instantiate(LadderPrefabPath, "Ladder_Tall_SelectionBase", new Vector3(-16f, -6.5f, 0f));
        ladder.GetComponent<VariableHeightLadder>().Height = 8;

        var fence = Instantiate(FencePrefabPath, "Fence_Wide_SelectionBase", new Vector3(-11.5f, -6f, 0f));
        fence.GetComponent<VariableWidthFence>().WidthUnits = 10;

        var wideFence = Instantiate(WideFencePrefabPath, "WideFence_SelectionBase", new Vector3(-3f, -7f, 0f));
        wideFence.GetComponent<VariableWidthWideFence>().WidthUnits = 16;

        var oneWay = Instantiate(OneWayPlatformPrefabPath, "OneWayPlatform_Wide_SelectionBase", new Vector3(6.5f, -4.5f, 0f));
        oneWay.GetComponent<VariableWidthOneWayPlatform>().Width = 6;

        Instantiate(HorizontalPlatformPrefabPath, "SolidMovingPlatform_Horizontal_SelectionBase", new Vector3(-2f, -0.5f, 0f));

        Instantiate(VerticalPlatformPrefabPath, "SolidMovingPlatform_Vertical_SelectionBase", new Vector3(8f, -1f, 0f));

        Instantiate(LeverPrefabPath, "Lever_Toggle_SelectionBase", new Vector3(14.5f, -5f, 0f));

        Instantiate(OneShotLeverPrefabPath, "Lever_OneShot_SelectionBase", new Vector3(14.5f, -8f, 0f));
    }

    private static GameObject Instantiate(string path, string name, Vector3 position)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (prefab == null)
        {
            throw new FileNotFoundException($"Missing prefab at '{path}'.");
        }

        var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        instance.name = name;
        instance.transform.position = position;
        return instance;
    }

    private static void CreateLabel(Transform parent, string text, Vector3 localPosition, float characterSize, Color color)
    {
        var labelObject = new GameObject("Label_" + text);
        labelObject.transform.SetParent(parent, false);
        labelObject.transform.localPosition = localPosition;
        var label = labelObject.AddComponent<TextMesh>();
        label.text = text;
        label.characterSize = characterSize;
        label.fontSize = 48;
        label.anchor = TextAnchor.MiddleLeft;
        label.color = color;
        label.GetComponent<MeshRenderer>().sortingOrder = 100;
    }

    private static Sprite LoadFirstSprite(string path)
    {
        var sprite = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().FirstOrDefault();
        if (sprite == null)
        {
            throw new FileNotFoundException($"Missing Sprite subasset at '{path}'.");
        }

        return sprite;
    }

    private static void ValidateTargetType<T>(List<string> errors) where T : Component
    {
        if (!Attribute.IsDefined(typeof(T), typeof(SelectionBaseAttribute)))
        {
            errors.Add($"{typeof(T).Name} is missing [SelectionBase].");
        }
    }

    private static void ValidateRoot<T>(GameObject[] roots, string rootName, List<string> errors) where T : Component
    {
        var root = roots.FirstOrDefault(candidate => candidate.name == rootName);
        if (root != null && root.GetComponent<T>() == null)
        {
            errors.Add($"'{rootName}' is missing {typeof(T).Name} on its root GameObject.");
        }
    }

    private static void ValidateRootBoxSelection(GameObject[] roots, string rootName, List<string> errors)
    {
        var root = roots.FirstOrDefault(candidate => candidate.name == rootName);
        if (root == null)
        {
            return;
        }

        var visualChild = root.GetComponentsInChildren<SpriteRenderer>(true)
            .FirstOrDefault(renderer => renderer.gameObject != root);
        if (visualChild != null && EnvironmentRootBoxSelection.ResolveRoot(visualChild.gameObject) != root)
        {
            errors.Add($"Root box selection cannot resolve '{rootName}' from a visual child.");
        }

        if (!EnvironmentRootBoxSelection.TryGetSelectionBounds(root, out var bounds) || bounds.size.sqrMagnitude <= 0f)
        {
            errors.Add($"Root box selection cannot calculate bounds for '{rootName}'.");
        }
    }
}
