using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public enum SceneFlowValidationSeverity
{
    Warning,
    Error
}

public readonly struct SceneFlowValidationMessage
{
    public SceneFlowValidationMessage(SceneFlowValidationSeverity severity, string message)
    {
        Severity = severity;
        Message = message;
    }

    public SceneFlowValidationSeverity Severity { get; }
    public string Message { get; }
}

public static class SceneFlowCatalogValidator
{
    private const string DefaultCatalogAssetPath = "Assets/Common/Resources/SceneFlow/SceneFlowCatalog.asset";

    [MenuItem("Tools/Braid Replica/Scene Flow/Validate Default Catalog")]
    public static void ValidateDefaultCatalogMenuItem()
    {
        var catalog = AssetDatabase.LoadAssetAtPath<SceneFlowCatalog>(DefaultCatalogAssetPath);
        if (catalog == null)
        {
            Debug.LogError($"[SceneFlow] No default catalog exists at '{DefaultCatalogAssetPath}'.");
            return;
        }

        var messages = Validate(catalog, validateSceneContents: true);
        LogMessages(messages);
    }

    public static IReadOnlyList<SceneFlowValidationMessage> Validate(SceneFlowCatalog catalog, bool validateSceneContents)
    {
        var messages = new List<SceneFlowValidationMessage>();
        if (catalog == null)
        {
            AddError(messages, "SceneFlowCatalog is missing.");
            return messages;
        }

        var maps = catalog.Maps;
        var mapIds = new HashSet<string>(StringComparer.Ordinal);
        var scenePaths = new HashSet<string>(StringComparer.Ordinal);
        var buildScenePaths = new HashSet<string>(
            EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path),
            StringComparer.Ordinal);
        var worldIds = new HashSet<int>();

        if (catalog.MainEntry == null)
        {
            AddError(messages, "Catalog must define its single MainEntry.");
        }

        for (var i = 0; i < maps.Count; i++)
        {
            var map = maps[i];
            if (map == null)
            {
                AddError(messages, $"Map entry at index {i} is null.");
                continue;
            }

            if (string.IsNullOrWhiteSpace(map.MapId))
            {
                AddError(messages, $"Map entry at index {i} has an empty mapId.");
            }
            else if (!mapIds.Add(map.MapId))
            {
                AddError(messages, $"Duplicate mapId '{map.MapId}'.");
            }

            if (string.IsNullOrWhiteSpace(map.ScenePath))
            {
                AddError(messages, $"Map '{map.MapId}' has an empty scene path.");
            }
            else
            {
                if (!scenePaths.Add(map.ScenePath))
                {
                    AddError(messages, $"Scene '{map.ScenePath}' is assigned to more than one map.");
                }

                if (AssetDatabase.LoadAssetAtPath<SceneAsset>(map.ScenePath) == null)
                {
                    AddError(messages, $"Map '{map.MapId}' references missing scene '{map.ScenePath}'.");
                }
                else if (!buildScenePaths.Contains(map.ScenePath))
                {
                    AddError(messages, $"Map '{map.MapId}' scene '{map.ScenePath}' is not enabled in Build Settings.");
                }
            }

            if (map.MapType == MapType.Level)
            {
                if (map.WorldId <= 0)
                {
                    AddError(messages, $"Level map '{map.MapId}' has no valid worldId.");
                }

                if (string.IsNullOrWhiteSpace(map.Title))
                {
                    AddError(messages, $"Level map '{map.MapId}' has an empty title.");
                }

                if (map.Icon == null)
                {
                    AddError(messages, $"Level map '{map.MapId}' is missing an icon.");
                }
            }
        }

        var worlds = catalog.Worlds;
        for (var worldIndex = 0; worldIndex < worlds.Count; worldIndex++)
        {
            var world = worlds[worldIndex];
            if (world == null)
            {
                AddError(messages, $"World entry at index {worldIndex} is null.");
                continue;
            }

            if (world.WorldId <= 0)
            {
                AddError(messages, $"World map '{world.MapId}' must have a positive worldId.");
            }
            else if (!worldIds.Add(world.WorldId))
            {
                AddError(messages, $"Duplicate worldId '{world.WorldId}'.");
            }
        }

        if (validateSceneContents)
        {
            // Always check the readiness handshake, even when metadata errors
            // (for example a missing level icon) would otherwise mask it.
            ValidateSceneBootstrapComponents(catalog, messages);
            if (!messages.Any(message => message.Severity == SceneFlowValidationSeverity.Error))
            {
                ValidateSceneContents(catalog, messages);
            }
        }

        return messages;
    }

    public static void LogMessages(IReadOnlyList<SceneFlowValidationMessage> messages)
    {
        if (messages.Count == 0)
        {
            Debug.Log("[SceneFlow] Catalog validation passed.");
            return;
        }

        for (var i = 0; i < messages.Count; i++)
        {
            if (messages[i].Severity == SceneFlowValidationSeverity.Error)
            {
                Debug.LogError($"[SceneFlow] {messages[i].Message}");
            }
            else
            {
                Debug.LogWarning($"[SceneFlow] {messages[i].Message}");
            }
        }
    }

    private static void ValidateSceneContents(SceneFlowCatalog catalog, List<SceneFlowValidationMessage> messages)
    {
        var openedScenes = new List<Scene>();
        var scenesByMapId = new Dictionary<string, Scene>(StringComparer.Ordinal);
        try
        {
            for (var i = 0; i < catalog.Maps.Count; i++)
            {
                var map = catalog.Maps[i];
                if (map == null || string.IsNullOrWhiteSpace(map.ScenePath))
                {
                    continue;
                }

                var scene = SceneManager.GetSceneByPath(map.ScenePath);
                if (!scene.isLoaded)
                {
                    scene = EditorSceneManager.OpenScene(map.ScenePath, OpenSceneMode.Additive);
                    openedScenes.Add(scene);
                }

                scenesByMapId[map.MapId] = scene;
            }

            var spawnPointsByMapId = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            for (var i = 0; i < catalog.Maps.Count; i++)
            {
                var map = catalog.Maps[i];
                if (map == null || !scenesByMapId.TryGetValue(map.MapId, out var scene))
                {
                    continue;
                }

                var roots = scene.GetRootGameObjects();
                var spawnPointIds = new HashSet<string>(StringComparer.Ordinal);
                var hasReadinessReporter = false;
                for (var rootIndex = 0; rootIndex < roots.Length; rootIndex++)
                {
                    var root = roots[rootIndex];
                    hasReadinessReporter |= map.MapType == MapType.Level
                        ? root.GetComponentInChildren<LevelSceneBootstrap>(true) != null
                        : root.GetComponentInChildren<SceneFlowSceneBootstrap>(true) != null;

                    var spawnPoints = root.GetComponentsInChildren<LevelSpawnPoint>(true);
                    for (var spawnIndex = 0; spawnIndex < spawnPoints.Length; spawnIndex++)
                    {
                        var spawnPointId = spawnPoints[spawnIndex].SpawnPointId;
                        if (!string.IsNullOrWhiteSpace(spawnPointId) && !spawnPointIds.Add(spawnPointId))
                        {
                            AddError(messages, $"Map '{map.MapId}' has duplicate LevelSpawnPoint id '{spawnPointId}'.");
                        }
                    }
                }

                if (!hasReadinessReporter)
                {
                    var requiredComponent = map.MapType == MapType.Level ? nameof(LevelSceneBootstrap) : nameof(SceneFlowSceneBootstrap);
                    AddError(messages, $"Map '{map.MapId}' is missing required {requiredComponent}.");
                }

                spawnPointsByMapId[map.MapId] = spawnPointIds;
            }

            for (var i = 0; i < catalog.Maps.Count; i++)
            {
                var sourceMap = catalog.Maps[i];
                if (sourceMap == null || !scenesByMapId.TryGetValue(sourceMap.MapId, out var scene))
                {
                    continue;
                }

                var roots = scene.GetRootGameObjects();
                for (var rootIndex = 0; rootIndex < roots.Length; rootIndex++)
                {
                    var portals = roots[rootIndex].GetComponentsInChildren<ScenePortal>(true);
                    for (var portalIndex = 0; portalIndex < portals.Length; portalIndex++)
                    {
                        ValidatePortal(catalog, sourceMap, portals[portalIndex], spawnPointsByMapId, messages);
                    }

                    var doors = roots[rootIndex].GetComponentsInChildren<LevelDoor>(true);
                    for (var doorIndex = 0; doorIndex < doors.Length; doorIndex++)
                    {
                        ValidateDoor(catalog, sourceMap, doors[doorIndex], scenesByMapId, messages);
                    }
                }
            }
        }
        finally
        {
            for (var i = openedScenes.Count - 1; i >= 0; i--)
            {
                EditorSceneManager.CloseScene(openedScenes[i], removeScene: true);
            }
        }
    }

    private static void ValidateSceneBootstrapComponents(SceneFlowCatalog catalog, List<SceneFlowValidationMessage> messages)
    {
        var openedScenes = new List<Scene>();
        try
        {
            for (var i = 0; i < catalog.Maps.Count; i++)
            {
                var map = catalog.Maps[i];
                if (map == null || string.IsNullOrWhiteSpace(map.ScenePath) ||
                    AssetDatabase.LoadAssetAtPath<SceneAsset>(map.ScenePath) == null)
                {
                    continue;
                }

                var scene = SceneManager.GetSceneByPath(map.ScenePath);
                if (!scene.isLoaded)
                {
                    scene = EditorSceneManager.OpenScene(map.ScenePath, OpenSceneMode.Additive);
                    openedScenes.Add(scene);
                }

                var expectedType = map.MapType == MapType.Level
                    ? typeof(LevelSceneBootstrap)
                    : typeof(SceneFlowSceneBootstrap);
                var found = false;
                var roots = scene.GetRootGameObjects();
                for (var rootIndex = 0; rootIndex < roots.Length && !found; rootIndex++)
                {
                    found = roots[rootIndex].GetComponentInChildren(expectedType, true) != null;
                }

                if (!found)
                {
                    AddError(messages, $"Map '{map.MapId}' is missing required {expectedType.Name}.");
                }
            }
        }
        finally
        {
            for (var i = openedScenes.Count - 1; i >= 0; i--)
            {
                EditorSceneManager.CloseScene(openedScenes[i], removeScene: true);
            }
        }
    }

    private static void ValidatePortal(
        SceneFlowCatalog catalog,
        MapDefinition sourceMap,
        ScenePortal portal,
        IReadOnlyDictionary<string, HashSet<string>> spawnPointsByMapId,
        List<SceneFlowValidationMessage> messages)
    {
        if (!catalog.TryGetMap(portal.TargetMapId, out var targetMap))
        {
            AddError(messages, $"ScenePortal '{portal.name}' in map '{sourceMap.MapId}' references unknown targetMapId '{portal.TargetMapId}'.");
            return;
        }

        if (!SceneFlowNavigation.TryValidateTransition(sourceMap, targetMap, SceneFlowEntryReason.Portal, out var error))
        {
            AddError(messages, $"ScenePortal '{portal.name}' in map '{sourceMap.MapId}' is invalid: {error}");
        }

        if (!string.IsNullOrWhiteSpace(portal.TargetSpawnPointId))
        {
            if (targetMap.MapType != MapType.Level || !spawnPointsByMapId.TryGetValue(targetMap.MapId, out var spawnPoints) ||
                !spawnPoints.Contains(portal.TargetSpawnPointId))
            {
                AddError(messages, $"ScenePortal '{portal.name}' requests missing target spawn point '{portal.TargetSpawnPointId}' in map '{targetMap.MapId}'.");
            }
        }
    }

    internal static void ValidateDoor(
        SceneFlowCatalog catalog,
        MapDefinition sourceMap,
        LevelDoor door,
        IReadOnlyDictionary<string, Scene> scenesByMapId,
        List<SceneFlowValidationMessage> messages)
    {
        ValidateGeneratedSourceDoorId(messages, catalog, sourceMap, door);

        if (door.TargetMode == LevelDoorTargetMode.WorldExit)
        {
            ValidateWorldExitDoor(catalog, sourceMap, door, scenesByMapId, messages);
            return;
        }

        if (string.IsNullOrWhiteSpace(door.TargetMapId))
        {
            AddError(messages, $"LevelDoor '{door.name}' in map '{sourceMap.MapId}' still uses legacy targetLevel '{door.TargetLevel}'. Migrate it to targetMapId.");
            return;
        }

        if (!catalog.TryGetMap(door.TargetMapId, out var targetMap))
        {
            AddError(messages, $"LevelDoor '{door.name}' in map '{sourceMap.MapId}' references unknown targetMapId '{door.TargetMapId}'.");
            return;
        }

        ValidateGeneratedDoorId(messages, door, targetMap.MapId, door.TargetDoorRole, door.TargetDoorId, "targetDoorId");

        if (!SceneFlowNavigation.TryValidateTransition(sourceMap, targetMap, SceneFlowEntryReason.Door, out var error))
        {
            AddError(messages, $"LevelDoor '{door.name}' in map '{sourceMap.MapId}' is invalid: {error}");
        }

        ValidateTargetDoorExists(messages, door, sourceMap, targetMap, door.TargetDoorId, scenesByMapId);
    }

    /// <summary>
    /// A WorldExit door deliberately carries no explicit target: the destination is derived at
    /// runtime from the scene's world (see <see cref="LevelDoor.TryResolveWorldExitTarget"/>), so
    /// validation has to resolve the destination with that same function instead of demanding a
    /// targetMapId. Validating the explicit fields here would reject every WorldExit door.
    /// </summary>
    private static void ValidateWorldExitDoor(
        SceneFlowCatalog catalog,
        MapDefinition sourceMap,
        LevelDoor door,
        IReadOnlyDictionary<string, Scene> scenesByMapId,
        List<SceneFlowValidationMessage> messages)
    {
        if (!LevelDoor.TryResolveWorldExitTarget(catalog, sourceMap, out var targetMapId, out var targetDoorId, out var resolveError))
        {
            AddError(messages,
                $"LevelDoor '{door.name}' in map '{sourceMap?.MapId}' uses WorldExit mode but cannot resolve its destination: {resolveError}");
            return;
        }

        if (!catalog.TryGetMap(targetMapId, out var targetMap))
        {
            AddError(messages,
                $"LevelDoor '{door.name}' in map '{sourceMap.MapId}' resolves its WorldExit destination to map '{targetMapId}', " +
                "but that map is not registered in SceneFlowCatalog.");
            return;
        }

        if (!SceneFlowNavigation.TryValidateTransition(sourceMap, targetMap, SceneFlowEntryReason.Door, out var routeError))
        {
            AddError(messages, $"LevelDoor '{door.name}' in map '{sourceMap.MapId}' is invalid: {routeError}");
        }

        ValidateTargetDoorExists(messages, door, sourceMap, targetMap, targetDoorId, scenesByMapId);
    }

    private static void ValidateTargetDoorExists(
        List<SceneFlowValidationMessage> messages,
        LevelDoor door,
        MapDefinition sourceMap,
        MapDefinition targetMap,
        string targetDoorId,
        IReadOnlyDictionary<string, Scene> scenesByMapId)
    {
        if (string.IsNullOrWhiteSpace(targetDoorId) || !scenesByMapId.TryGetValue(targetMap.MapId, out var targetScene))
        {
            return;
        }

        var targetDoorExists = targetScene.GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<LevelDoor>(true))
            .Any(candidate => string.Equals(candidate.DoorId, targetDoorId, StringComparison.Ordinal));
        if (!targetDoorExists)
        {
            AddError(messages,
                $"LevelDoor '{door.name}' in map '{sourceMap.MapId}' targets doorId '{targetDoorId}', " +
                $"but that door does not exist in target map '{targetMap.MapId}'.");
        }
    }

    private static void ValidateGeneratedDoorId(
        List<SceneFlowValidationMessage> messages,
        LevelDoor door,
        string mapId,
        DoorEndpointRole role,
        string configuredId,
        string fieldName)
    {
        if (role == DoorEndpointRole.Custom)
        {
            return;
        }

        if (!LevelDoor.TryGetGeneratedDoorId(mapId, role, out var expectedId))
        {
            AddError(messages,
                $"LevelDoor '{door.name}' has unsupported {fieldName} role '{role}'. Use Custom, Entry, or Exit.");
            return;
        }

        if (!string.Equals(configuredId?.Trim(), expectedId, StringComparison.Ordinal))
        {
            AddError(messages,
                $"LevelDoor '{door.name}' has {fieldName} '{configuredId}', but role '{role}' in map '{mapId}' requires '{expectedId}'.");
        }
    }

    private static void ValidateGeneratedSourceDoorId(
        List<SceneFlowValidationMessage> messages,
        SceneFlowCatalog catalog,
        MapDefinition sourceMap,
        LevelDoor door)
    {
        var kind = DoorIdGenerationPolicy.GetKind(door);
        if (kind == DoorIdGenerationKind.Custom)
        {
            return;
        }

        if (kind == DoorIdGenerationKind.LevelEntryDoor && door.DoorRole != DoorEndpointRole.Entry)
        {
            AddError(messages,
                $"LevelEntryDoor '{door.name}' must use Door Purpose Entry, but is configured as '{door.DoorRole}'.");
        }

        if (!DoorIdGenerationPolicy.TryGetGeneratedDoorId(door, catalog, sourceMap, out var expectedId, out var error))
        {
            if (!string.IsNullOrWhiteSpace(error))
            {
                AddError(messages, $"LevelDoor '{door.name}' cannot generate its Door ID: {error}");
            }

            return;
        }

        if (!string.Equals(door.DoorId?.Trim(), expectedId, StringComparison.Ordinal))
        {
            AddError(messages,
                $"LevelDoor '{door.name}' has doorId '{door.DoorId}', but its {DoorIdGenerationPolicy.GetDisplayName(kind)} rule requires '{expectedId}'.");
        }
    }

    private static void AddError(List<SceneFlowValidationMessage> messages, string message)
    {
        messages.Add(new SceneFlowValidationMessage(SceneFlowValidationSeverity.Error, message));
    }
}

public sealed class SceneFlowBuildValidator : IPreprocessBuildWithReport
{
    private const string DefaultCatalogAssetPath = "Assets/Common/Resources/SceneFlow/SceneFlowCatalog.asset";
    public const string PerformanceValidationBypassSessionKey =
        "BraidReplica.SceneFlowBuildValidator.PerformanceValidationBypass";

    public int callbackOrder => 0;

    public void OnPreprocessBuild(BuildReport report)
    {
        if (SessionState.GetBool(PerformanceValidationBypassSessionKey, false))
        {
            Debug.LogWarning("[SceneFlow] Build validation is temporarily bypassed for an isolated performance validation build.");
            return;
        }

        var catalog = AssetDatabase.LoadAssetAtPath<SceneFlowCatalog>(DefaultCatalogAssetPath);
        if (catalog == null)
        {
            return;
        }

        var messages = SceneFlowCatalogValidator.Validate(catalog, validateSceneContents: true);
        SceneFlowCatalogValidator.LogMessages(messages);
        var errors = messages.Where(message => message.Severity == SceneFlowValidationSeverity.Error)
            .Select(message => message.Message)
            .ToArray();
        if (errors.Length > 0)
        {
            throw new BuildFailedException("SceneFlowCatalog validation failed:\n- " + string.Join("\n- ", errors));
        }
    }
}
