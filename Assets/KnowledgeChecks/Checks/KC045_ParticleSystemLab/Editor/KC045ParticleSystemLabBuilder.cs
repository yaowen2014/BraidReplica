using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class KC045ParticleSystemLabBuilder
{
    private const string CheckRoot = "Assets/KnowledgeChecks/Checks/KC045_ParticleSystemLab";
    private const string SceneDirectory = CheckRoot + "/Scenes";
    private const string PrefabDirectory = CheckRoot + "/Prefabs";
    private const string MaterialDirectory = CheckRoot + "/Materials";
    private const string ScenePath = SceneDirectory + "/KC045_ParticleSystemLab.unity";
    private const string ParticleMaterialPath = MaterialDirectory + "/KC045_ParticleUnlit.mat";
    private const string AppearanceParticleMaterialPath = MaterialDirectory + "/KC045_AppearanceParticle.mat";

    [MenuItem("Tools/KC045/Build Or Rebuild Particle System Lab")]
    public static void BuildOrRebuild()
    {
        EnsureDirectories();
        var particleMaterial = BuildOrRebuildParticleMaterial();
        var appearanceParticleMaterial = BuildOrCreateAppearanceParticleMaterial(particleMaterial);
        var stationPrefabs = BuildOrRebuildStationPrefabs(particleMaterial, appearanceParticleMaterial);
        BuildOrRebuildScene(stationPrefabs);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("KC045 Particle System Lab rebuilt at " + ScenePath);
    }

    private static void EnsureDirectories()
    {
        Directory.CreateDirectory(SceneDirectory);
        Directory.CreateDirectory(PrefabDirectory);
        Directory.CreateDirectory(MaterialDirectory);
    }

    private static Material BuildOrRebuildParticleMaterial()
    {
        var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null)
        {
            throw new FileNotFoundException("Missing Universal Render Pipeline/Particles/Unlit shader.");
        }

        var material = AssetDatabase.LoadAssetAtPath<Material>(ParticleMaterialPath);
        if (material == null)
        {
            material = new Material(shader) { name = "KC045_ParticleUnlit" };
            AssetDatabase.CreateAsset(material, ParticleMaterialPath);
        }
        else
        {
            material.shader = shader;
        }

        if (material.HasProperty("_BaseColor"))
        {
            material.SetColor("_BaseColor", Color.white);
        }

        EditorUtility.SetDirty(material);
        return material;
    }

    private static Material BuildOrCreateAppearanceParticleMaterial(Material sourceMaterial)
    {
        var material = AssetDatabase.LoadAssetAtPath<Material>(AppearanceParticleMaterialPath);
        if (material != null)
        {
            // This material is deliberately hands-off after its first creation so a
            // manually assigned Base Map survives every KC045 rebuild.
            return material;
        }

        material = new Material(sourceMaterial) { name = "KC045_AppearanceParticle" };
        AssetDatabase.CreateAsset(material, AppearanceParticleMaterialPath);
        return material;
    }

    private static ParticleSystem[] BuildOrRebuildStationPrefabs(Material particleMaterial, Material appearanceParticleMaterial)
    {
        return new[]
        {
            BuildEmissionPrefab(particleMaterial),
            BuildMotionPrefab(particleMaterial),
            BuildAppearancePrefab(appearanceParticleMaterial),
            BuildLifecyclePrefab(particleMaterial)
        };
    }

    private static ParticleSystem BuildEmissionPrefab(Material material)
    {
        var root = CreateBaseParticleSystem("KC045_EmissionStation", material);
        var ps = root.GetComponent<ParticleSystem>();
        var main = ps.main;
        main.startDelay = 0.2f;
        main.startLifetime = 2.2f;
        main.startSpeed = 0.35f;
        main.startSize = 0.30f;
        main.startColor = new Color(1f, 0.52f, 0.1f);
        var emission = ps.emission;
        emission.rateOverTime = 18f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0.15f, 24, 24, 1, 2f) });
        var velocity = ps.velocityOverLifetime;
        velocity.enabled = true;
        velocity.space = ParticleSystemSimulationSpace.World;
        velocity.y = 1.25f;
        return SavePrefab(root, PrefabDirectory + "/KC045_EmissionStation.prefab");
    }

    private static ParticleSystem BuildMotionPrefab(Material material)
    {
        var root = CreateBaseParticleSystem("KC045_MotionStation", material);
        var ps = root.GetComponent<ParticleSystem>();
        var main = ps.main;
        main.startLifetime = 3.1f;
        main.startSpeed = 2.4f;
        main.startSize = 0.22f;
        main.startColor = new Color(0.25f, 0.82f, 1f);
        main.gravityModifier = 0.35f;
        var shape = ps.shape;
        shape.radius = 0.32f;
        var velocity = ps.velocityOverLifetime;
        velocity.enabled = true;
        velocity.space = ParticleSystemSimulationSpace.World;
        velocity.x = 0.7f;
        velocity.y = 0.55f;
        var noise = ps.noise;
        noise.enabled = true;
        noise.strength = 0.22f;
        noise.frequency = 0.5f;
        return SavePrefab(root, PrefabDirectory + "/KC045_MotionStation.prefab");
    }

    private static ParticleSystem BuildAppearancePrefab(Material material)
    {
        var root = CreateBaseParticleSystem("KC045_AppearanceStation", material);
        var ps = root.GetComponent<ParticleSystem>();
        var main = ps.main;
        main.startLifetime = 2.5f;
        main.startSpeed = 1.1f;
        main.startSize = 0.34f;
        main.startColor = new Color(0.8f, 0.3f, 1f);
        var color = ps.colorOverLifetime;
        color.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(new Color(1f, 0.32f, 0.88f), 0f), new GradientColorKey(new Color(0.34f, 0.72f, 1f), 0.55f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f), new GradientAlphaKey(0.78f, 0.65f), new GradientAlphaKey(0f, 1f) });
        color.color = gradient;
        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.25f), new Keyframe(0.2f, 1f), new Keyframe(1f, 1.75f)));
        var velocity = ps.velocityOverLifetime;
        velocity.enabled = true;
        velocity.y = 1.05f;
        return SavePrefab(root, PrefabDirectory + "/KC045_AppearanceStation.prefab");
    }

    private static ParticleSystem BuildLifecyclePrefab(Material material)
    {
        var root = CreateBaseParticleSystem("KC045_LifecycleStation", material);
        var ps = root.GetComponent<ParticleSystem>();
        var main = ps.main;
        main.startLifetime = 2.5f;
        main.startSpeed = 0.55f;
        main.startSize = 0.26f;
        main.startColor = new Color(0.2f, 1f, 0.65f);
        main.maxParticles = 80;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.stopAction = ParticleSystemStopAction.Callback;
        var emission = ps.emission;
        emission.rateOverTime = 18f;
        var velocity = ps.velocityOverLifetime;
        velocity.enabled = true;
        velocity.y = 0.9f;
        root.AddComponent<KC045ParticleSystemStopReporter>();
        return SavePrefab(root, PrefabDirectory + "/KC045_LifecycleStation.prefab");
    }

    private static GameObject CreateBaseParticleSystem(string name, Material material)
    {
        var root = new GameObject(name);
        root.SetActive(false);
        var ps = root.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.playOnAwake = false;
        main.loop = true;
        main.duration = 3f;
        main.startLifetime = 2.5f;
        main.startSpeed = 0.3f;
        main.startSize = 0.28f;
        main.maxParticles = 150;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        var emission = ps.emission;
        emission.rateOverTime = 10f;
        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = 0.16f;
        var renderer = root.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.sortingOrder = 5;
        renderer.sharedMaterial = material;
        return root;
    }

    private static ParticleSystem SavePrefab(GameObject root, string path)
    {
        root.SetActive(true);
        var prefabRoot = PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
        return prefabRoot.GetComponent<ParticleSystem>();
    }

    private static void BuildOrRebuildScene(ParticleSystem[] stationPrefabs)
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        scene.name = "KC045_ParticleSystemLab";

        var cameraObject = new GameObject("Main Camera");
        var camera = cameraObject.AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = 5.2f;
        camera.backgroundColor = new Color(0.035f, 0.06f, 0.12f);
        camera.clearFlags = CameraClearFlags.SolidColor;
        cameraObject.transform.position = new Vector3(0f, 0.35f, -10f);

        var root = new GameObject("KC045_ParticleSystemLab");
        var controller = root.AddComponent<KC045ParticleSystemLabController>();
        var serializedController = new SerializedObject(controller);
        var prefabReferences = serializedController.FindProperty("stationPrefabs");
        prefabReferences.arraySize = stationPrefabs.Length;
        for (var i = 0; i < stationPrefabs.Length; i++)
        {
            prefabReferences.GetArrayElementAtIndex(i).objectReferenceValue = stationPrefabs[i];
        }
        serializedController.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.SaveScene(scene, ScenePath);
    }
}
