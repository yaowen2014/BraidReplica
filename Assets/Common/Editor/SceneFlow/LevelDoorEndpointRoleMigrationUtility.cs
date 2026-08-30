using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class LevelDoorEndpointRoleMigrationUtility
{
    private const string DefaultCatalogAssetPath = "Assets/Common/Resources/SceneFlow/SceneFlowCatalog.asset";

    [MenuItem("Tools/Braid Replica/Scene Flow/Preview Level Door Endpoint Role Migration")]
    public static void PreviewMigration()
    {
        if (!TryLoadCatalog(out var catalog))
        {
            return;
        }

        var result = ClassifyDoors(catalog, applyChanges: false);
        Debug.Log($"[SceneFlow] LevelDoor endpoint role migration preview. " +
                  $"Doors: {result.DoorCount}; standard source IDs: {result.StandardDoorIdCount}; custom source IDs: {result.CustomDoorIdCount}; " +
                  $"standard target IDs: {result.StandardTargetDoorIdCount}; custom target IDs: {result.CustomTargetDoorIdCount}; changes: {result.ChangeCount}.");
    }

    [MenuItem("Tools/Braid Replica/Scene Flow/Migrate Level Door Endpoint Roles")]
    public static void MigrateEndpointRoles()
    {
        if (!TryLoadCatalog(out var catalog))
        {
            return;
        }

        var preview = ClassifyDoors(catalog, applyChanges: false);
        if (preview.ChangeCount == 0)
        {
            Debug.Log("[SceneFlow] LevelDoor endpoint role migration found no changes.");
            return;
        }

        if (!EditorUtility.DisplayDialog(
                "Migrate Level Door Endpoint Roles",
                $"This will classify {preview.ChangeCount} LevelDoor endpoint role fields and save the affected catalog scenes. " +
                "Existing string IDs will not be renamed. Use version control to revert the migration if needed.",
                "Migrate and Save",
                "Cancel"))
        {
            return;
        }

        RunMigration(catalog);
    }

    public static void MigrateEndpointRolesWithoutConfirmation()
    {
        if (!TryLoadCatalog(out var catalog))
        {
            return;
        }

        RunMigration(catalog);
    }

    private static void RunMigration(SceneFlowCatalog catalog)
    {
        var result = ClassifyDoors(catalog, applyChanges: true);
        Debug.Log($"[SceneFlow] Migrated LevelDoor endpoint roles. " +
                  $"Doors: {result.DoorCount}; standard source IDs: {result.StandardDoorIdCount}; custom source IDs: {result.CustomDoorIdCount}; " +
                  $"standard target IDs: {result.StandardTargetDoorIdCount}; custom target IDs: {result.CustomTargetDoorIdCount}; changes saved: {result.ChangeCount}.");
    }

    private static bool TryLoadCatalog(out SceneFlowCatalog catalog)
    {
        catalog = AssetDatabase.LoadAssetAtPath<SceneFlowCatalog>(DefaultCatalogAssetPath);
        if (catalog != null)
        {
            return true;
        }

        Debug.LogError($"[SceneFlow] No default catalog exists at '{DefaultCatalogAssetPath}'.");
        return false;
    }

    private static MigrationResult ClassifyDoors(SceneFlowCatalog catalog, bool applyChanges)
    {
        var result = new MigrationResult();
        var openedScenes = new List<Scene>();
        try
        {
            for (var mapIndex = 0; mapIndex < catalog.Maps.Count; mapIndex++)
            {
                var sourceMap = catalog.Maps[mapIndex];
                if (sourceMap == null || string.IsNullOrWhiteSpace(sourceMap.ScenePath) ||
                    AssetDatabase.LoadAssetAtPath<SceneAsset>(sourceMap.ScenePath) == null)
                {
                    continue;
                }

                var scene = SceneManager.GetSceneByPath(sourceMap.ScenePath);
                if (!scene.isLoaded)
                {
                    scene = EditorSceneManager.OpenScene(sourceMap.ScenePath, OpenSceneMode.Additive);
                    openedScenes.Add(scene);
                }

                var sceneChanged = false;
                var roots = scene.GetRootGameObjects();
                for (var rootIndex = 0; rootIndex < roots.Length; rootIndex++)
                {
                    var doors = roots[rootIndex].GetComponentsInChildren<LevelDoor>(true);
                    for (var doorIndex = 0; doorIndex < doors.Length; doorIndex++)
                    {
                        var door = doors[doorIndex];
                        result.DoorCount++;

                        var sourceRole = DoorIdGenerationPolicy.InferRole(door, catalog, sourceMap);
                        var targetRole = catalog.TryGetMap(door.TargetMapId, out var targetMap)
                            ? InferRole(targetMap.MapId, door.TargetDoorId)
                            : DoorEndpointRole.Custom;

                        if (sourceRole == DoorEndpointRole.Custom)
                        {
                            result.CustomDoorIdCount++;
                        }
                        else
                        {
                            result.StandardDoorIdCount++;
                        }

                        if (targetRole == DoorEndpointRole.Custom)
                        {
                            result.CustomTargetDoorIdCount++;
                        }
                        else
                        {
                            result.StandardTargetDoorIdCount++;
                        }

                        if (!TrySetRolesAndGeneratedDoorId(door, catalog, sourceMap, sourceRole, targetRole, applyChanges))
                        {
                            continue;
                        }

                        result.ChangeCount++;
                        sceneChanged = true;
                    }
                }

                if (applyChanges && sceneChanged)
                {
                    EditorSceneManager.MarkSceneDirty(scene);
                    EditorSceneManager.SaveScene(scene);
                }
            }
        }
        finally
        {
            for (var sceneIndex = openedScenes.Count - 1; sceneIndex >= 0; sceneIndex--)
            {
                EditorSceneManager.CloseScene(openedScenes[sceneIndex], removeScene: true);
            }
        }

        return result;
    }

    private static DoorEndpointRole InferRole(string mapId, string doorId)
    {
        if (LevelDoor.TryGetGeneratedDoorId(mapId, DoorEndpointRole.Entry, out var entryId) &&
            string.Equals(entryId, doorId?.Trim(), StringComparison.Ordinal))
        {
            return DoorEndpointRole.Entry;
        }

        if (LevelDoor.TryGetGeneratedDoorId(mapId, DoorEndpointRole.Exit, out var exitId) &&
            string.Equals(exitId, doorId?.Trim(), StringComparison.Ordinal))
        {
            return DoorEndpointRole.Exit;
        }

        return DoorEndpointRole.Custom;
    }

    private static bool TrySetRolesAndGeneratedDoorId(
        LevelDoor door,
        SceneFlowCatalog catalog,
        MapDefinition sourceMap,
        DoorEndpointRole sourceRole,
        DoorEndpointRole targetRole,
        bool applyChanges)
    {
        var serializedDoor = new SerializedObject(door);
        var sourceRoleProperty = serializedDoor.FindProperty("doorRole");
        var targetRoleProperty = serializedDoor.FindProperty("targetDoorRole");
        var changed = sourceRoleProperty.enumValueIndex != (int)sourceRole ||
                      targetRoleProperty.enumValueIndex != (int)targetRole;
        var doorIdProperty = serializedDoor.FindProperty("doorId");
        var generatedDoorId = string.Empty;
        if (DoorIdGenerationPolicy.TryGetGeneratedDoorId(door, catalog, sourceMap, sourceRole, out generatedDoorId, out _) &&
            !string.Equals(doorIdProperty.stringValue, generatedDoorId, StringComparison.Ordinal))
        {
            changed = true;
        }

        if (!changed || !applyChanges)
        {
            return changed;
        }

        Undo.RecordObject(door, "Migrate Level Door Endpoint Roles");
        sourceRoleProperty.enumValueIndex = (int)sourceRole;
        targetRoleProperty.enumValueIndex = (int)targetRole;
        if (!string.IsNullOrEmpty(generatedDoorId))
        {
            doorIdProperty.stringValue = generatedDoorId;
        }
        serializedDoor.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(door);
        return true;
    }

    private sealed class MigrationResult
    {
        public int DoorCount;
        public int StandardDoorIdCount;
        public int CustomDoorIdCount;
        public int StandardTargetDoorIdCount;
        public int CustomTargetDoorIdCount;
        public int ChangeCount;
    }
}
