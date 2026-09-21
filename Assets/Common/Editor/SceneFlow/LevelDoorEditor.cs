using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[CustomEditor(typeof(LevelDoor))]
public sealed class LevelDoorEditor : Editor
{
    private const string DefaultCatalogAssetPath = "Assets/Common/Resources/SceneFlow/SceneFlowCatalog.asset";

    private SerializedProperty doorIdProperty;
    private SerializedProperty targetMapIdProperty;
    private SerializedProperty targetLevelProperty;
    private SerializedProperty targetDoorIdProperty;
    private SerializedProperty doorRoleProperty;
    private SerializedProperty targetDoorRoleProperty;
    private SerializedProperty defaultEntryProperty;
    private SerializedProperty targetModeProperty;
    private SerializedProperty audioSourceProperty;
    private SerializedProperty doorOpenClipsProperty;

    private string cachedTargetMapId;
    private List<string> cachedTargetDoorIds = new();

    private void OnEnable()
    {
        doorIdProperty = serializedObject.FindProperty("doorId");
        targetMapIdProperty = serializedObject.FindProperty("targetMapId");
        targetLevelProperty = serializedObject.FindProperty("targetLevel");
        targetDoorIdProperty = serializedObject.FindProperty("targetDoorId");
        doorRoleProperty = serializedObject.FindProperty("doorRole");
        targetDoorRoleProperty = serializedObject.FindProperty("targetDoorRole");
        defaultEntryProperty = serializedObject.FindProperty("isDefaultEntry");
        targetModeProperty = serializedObject.FindProperty("targetMode");
        audioSourceProperty = serializedObject.FindProperty("audioSource");
        doorOpenClipsProperty = serializedObject.FindProperty("doorOpenClips");
    }

    public override void OnInspectorGUI()
    {
        if (targets.Length != 1)
        {
            EditorGUILayout.HelpBox("Configure door endpoints one LevelDoor at a time.", MessageType.Info);
            DrawDefaultInspector();
            return;
        }

        var door = (LevelDoor)target;
        var catalog = AssetDatabase.LoadAssetAtPath<SceneFlowCatalog>(DefaultCatalogAssetPath);
        MapDefinition sourceMap = null;
        var hasSourceMap = catalog != null && catalog.TryGetMapForScene(door.gameObject.scene, out sourceMap);

        serializedObject.Update();
        DrawDoorIdentity(door, hasSourceMap ? sourceMap : null);
        DrawTarget(door, catalog, hasSourceMap ? sourceMap : null);
        EditorGUILayout.Space();
        EditorGUILayout.PropertyField(defaultEntryProperty);
        EditorGUILayout.PropertyField(audioSourceProperty);
        EditorGUILayout.PropertyField(doorOpenClipsProperty, includeChildren: true);

        if (serializedObject.ApplyModifiedProperties())
        {
            cachedTargetMapId = null;
        }

        if (SynchronizeGeneratedIds(door, catalog, hasSourceMap ? sourceMap : null))
        {
            Repaint();
        }
    }

    private void DrawDoorIdentity(LevelDoor door, MapDefinition sourceMap)
    {
        EditorGUILayout.LabelField("Door Identity", EditorStyles.boldLabel);
        var kind = DoorIdGenerationPolicy.GetKind(door);
        EditorGUILayout.LabelField("Generation Rule", DoorIdGenerationPolicy.GetDisplayName(kind));

        if (kind == DoorIdGenerationKind.LevelEntryDoor)
        {
            EditorGUILayout.LabelField("Door Purpose", DoorEndpointRole.Entry.ToString());
        }
        else
        {
            EditorGUILayout.PropertyField(doorRoleProperty, new GUIContent("Door Purpose"));
        }

        var role = DoorIdGenerationPolicy.GetEffectiveRole(door);
        var hasGeneratedId = DoorIdGenerationPolicy.TryGetGeneratedDoorId(door, AssetDatabase.LoadAssetAtPath<SceneFlowCatalog>(DefaultCatalogAssetPath), sourceMap, out var generatedId, out var generationError);
        if (hasGeneratedId)
        {
            EditorGUILayout.SelectableLabel(generatedId, EditorStyles.textField, GUILayout.Height(EditorGUIUtility.singleLineHeight));
            EditorGUILayout.LabelField("Generated Door ID", EditorStyles.miniLabel);
        }
        else if (!string.IsNullOrWhiteSpace(generationError))
        {
            EditorGUILayout.HelpBox(generationError, MessageType.Error);
            EditorGUILayout.PropertyField(doorIdProperty, new GUIContent("Door ID"));
        }
        else if (role == DoorEndpointRole.Custom)
        {
            EditorGUILayout.PropertyField(doorIdProperty, new GUIContent("Door ID"));
        }
        else
        {
            EditorGUILayout.PropertyField(doorIdProperty, new GUIContent("Door ID"));
        }

        var configuredId = !hasGeneratedId
            ? doorIdProperty.stringValue.Trim()
            : generatedId;
        if (!string.IsNullOrWhiteSpace(configuredId) && CountDoorsWithId(door.gameObject.scene, configuredId) > 1)
        {
            EditorGUILayout.HelpBox($"Door ID '{configuredId}' is duplicated in this scene.", MessageType.Error);
        }
    }

    private void DrawTarget(LevelDoor door, SceneFlowCatalog catalog, MapDefinition sourceMap)
    {
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Door Destination", EditorStyles.boldLabel);

        if (targetModeProperty != null)
        {
            EditorGUILayout.PropertyField(targetModeProperty, new GUIContent("Target Mode"));
        }

        var targetMode = targetModeProperty == null
            ? LevelDoorTargetMode.Explicit
            : (LevelDoorTargetMode)targetModeProperty.enumValueIndex;
        if (targetMode == LevelDoorTargetMode.WorldExit)
        {
            DrawWorldExitTargetPreview(door, catalog, sourceMap);
            return;
        }

        DrawTargetMapSelector(catalog, sourceMap);

        if (string.IsNullOrWhiteSpace(targetMapIdProperty.stringValue))
        {
            EditorGUILayout.HelpBox("This door uses legacy targetLevel until a target map is selected.", MessageType.Warning);
            EditorGUILayout.PropertyField(targetLevelProperty, new GUIContent("Legacy Target Level"));
            EditorGUILayout.PropertyField(targetDoorIdProperty, new GUIContent("Target Door ID"));
            return;
        }

        EditorGUILayout.PropertyField(targetDoorRoleProperty, new GUIContent("Target Door Role"));
        var targetRole = (DoorEndpointRole)targetDoorRoleProperty.enumValueIndex;
        if (targetRole == DoorEndpointRole.Custom)
        {
            DrawCustomTargetDoorSelector(catalog);
            return;
        }

        if (!LevelDoor.TryGetGeneratedDoorId(targetMapIdProperty.stringValue, targetRole, out var generatedTargetDoorId))
        {
            EditorGUILayout.HelpBox("Select a valid target map before using a generated target door ID.", MessageType.Error);
            EditorGUILayout.PropertyField(targetDoorIdProperty, new GUIContent("Target Door ID"));
            return;
        }

        EditorGUILayout.SelectableLabel(generatedTargetDoorId, EditorStyles.textField, GUILayout.Height(EditorGUIUtility.singleLineHeight));
        EditorGUILayout.LabelField("Generated Target Door ID", EditorStyles.miniLabel);
        DrawTargetDoorExistenceHint(catalog, generatedTargetDoorId);

        if (!string.IsNullOrWhiteSpace(targetLevelProperty.stringValue))
        {
            EditorGUILayout.HelpBox("targetLevel is legacy data and is ignored while Target Map is set.", MessageType.Info);
        }
    }

    /// <summary>
    /// A WorldExit door resolves its destination at runtime from the scene it lives in,
    /// so the Inspector shows the resolved values instead of editable target fields.
    /// </summary>
    private void DrawWorldExitTargetPreview(LevelDoor door, SceneFlowCatalog catalog, MapDefinition sourceMap)
    {
        EditorGUILayout.HelpBox(
            "WorldExit：退出当前 World，回到 Main 场景里本 World 的入口门（world{N}_entry）。" +
            "目标在运行时按当前场景推断，Target Map / Target Door ID / Legacy Target Level 在此模式下不生效。",
            MessageType.Info);

        if (LevelDoor.TryResolveWorldExitTarget(catalog, sourceMap, out var targetMapId, out var targetDoorId, out var error))
        {
            EditorGUILayout.LabelField("Resolved Target Map", targetMapId);
            EditorGUILayout.LabelField("Resolved Target Door ID", targetDoorId);

            // Surface route problems here instead of at runtime: a level door may only reach
            // MainEntry through a door transition (SceneFlowNavigation).
            if (catalog != null && sourceMap != null &&
                catalog.TryGetMap(targetMapId, out var resolvedTargetMap) &&
                !SceneFlowNavigation.TryValidateTransition(
                    sourceMap, resolvedTargetMap, SceneFlowEntryReason.Door, out var routeError))
            {
                EditorGUILayout.HelpBox(routeError, MessageType.Error);
            }
            else
            {
                DrawTargetDoorExistenceHint(catalog, targetDoorId);
            }
        }
        else
        {
            EditorGUILayout.HelpBox(error, MessageType.Error);
        }

        if (!string.IsNullOrWhiteSpace(targetMapIdProperty.stringValue) ||
            !string.IsNullOrWhiteSpace(targetDoorIdProperty.stringValue))
        {
            EditorGUILayout.HelpBox(
                "场景实例上残留了显式模式的目标值；WorldExit 模式下会被忽略，可清空以免误导。",
                MessageType.Warning);
        }
    }

    private void DrawTargetMapSelector(SceneFlowCatalog catalog, MapDefinition sourceMap)
    {
        if (catalog == null)
        {
            EditorGUILayout.HelpBox("SceneFlowCatalog is missing. Target Map cannot be selected.", MessageType.Error);
            EditorGUILayout.PropertyField(targetMapIdProperty);
            return;
        }

        var mapIds = new List<string> { string.Empty };
        var labels = new List<string> { "<None / Legacy Target Level>" };
        for (var i = 0; i < catalog.Maps.Count; i++)
        {
            var map = catalog.Maps[i];
            if (map == null || string.IsNullOrWhiteSpace(map.MapId))
            {
                continue;
            }

            if (sourceMap != null && !SceneFlowNavigation.TryValidateTransition(sourceMap, map, SceneFlowEntryReason.Door, out _))
            {
                continue;
            }

            mapIds.Add(map.MapId);
            labels.Add($"{map.MapId} ({map.MapType})");
        }

        var currentMapId = targetMapIdProperty.stringValue.Trim();
        var selectedIndex = mapIds.IndexOf(currentMapId);
        if (selectedIndex < 0)
        {
            mapIds.Add(currentMapId);
            labels.Add($"{currentMapId} (invalid or unavailable)");
            selectedIndex = mapIds.Count - 1;
        }

        var nextIndex = EditorGUILayout.Popup("Target Map", selectedIndex, labels.ToArray());
        if (nextIndex != selectedIndex)
        {
            targetMapIdProperty.stringValue = mapIds[nextIndex];
            cachedTargetMapId = null;
        }
    }

    private void DrawCustomTargetDoorSelector(SceneFlowCatalog catalog)
    {
        RefreshTargetDoorIdsIfNeeded(catalog);
        if (cachedTargetDoorIds.Count > 0)
        {
            var labels = new List<string> { "<Keep custom text>" };
            labels.AddRange(cachedTargetDoorIds);
            var currentIndex = cachedTargetDoorIds.IndexOf(targetDoorIdProperty.stringValue.Trim());
            var selectedIndex = EditorGUILayout.Popup("Known Target Door", currentIndex + 1, labels.ToArray());
            if (selectedIndex > 0)
            {
                targetDoorIdProperty.stringValue = cachedTargetDoorIds[selectedIndex - 1];
            }
        }
        else
        {
            EditorGUILayout.HelpBox("No LevelDoor IDs were found in the target scene. Enter a custom ID only when that scene will provide it.", MessageType.Warning);
        }

        EditorGUILayout.PropertyField(targetDoorIdProperty, new GUIContent("Custom Target Door ID"));
        if (GUILayout.Button("Refresh Target Door Choices"))
        {
            cachedTargetMapId = null;
            RefreshTargetDoorIdsIfNeeded(catalog);
        }
    }

    private void DrawTargetDoorExistenceHint(SceneFlowCatalog catalog, string targetDoorId)
    {
        RefreshTargetDoorIdsIfNeeded(catalog);
        if (!cachedTargetDoorIds.Contains(targetDoorId))
        {
            EditorGUILayout.HelpBox($"The target scene does not currently contain '{targetDoorId}'. Use Custom for a deliberately non-standard endpoint.", MessageType.Warning);
        }
    }

    private void RefreshTargetDoorIdsIfNeeded(SceneFlowCatalog catalog)
    {
        var targetMapId = targetMapIdProperty.stringValue.Trim();
        if (string.Equals(cachedTargetMapId, targetMapId, StringComparison.Ordinal))
        {
            return;
        }

        cachedTargetMapId = targetMapId;
        cachedTargetDoorIds = CollectDoorIds(catalog, targetMapId);
    }

    private static List<string> CollectDoorIds(SceneFlowCatalog catalog, string targetMapId)
    {
        if (catalog == null || !catalog.TryGetMap(targetMapId, out var targetMap) ||
            string.IsNullOrWhiteSpace(targetMap.ScenePath) ||
            AssetDatabase.LoadAssetAtPath<SceneAsset>(targetMap.ScenePath) == null)
        {
            return new List<string>();
        }

        var scene = SceneManager.GetSceneByPath(targetMap.ScenePath);
        var wasAlreadyLoaded = scene.isLoaded;
        if (!wasAlreadyLoaded)
        {
            scene = EditorSceneManager.OpenScene(targetMap.ScenePath, OpenSceneMode.Additive);
        }

        try
        {
            return scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<LevelDoor>(true))
                .Select(door => door.DoorId?.Trim())
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Distinct(StringComparer.Ordinal)
                .OrderBy(id => id, StringComparer.Ordinal)
                .ToList();
        }
        finally
        {
            if (!wasAlreadyLoaded)
            {
                EditorSceneManager.CloseScene(scene, removeScene: true);
            }
        }
    }

    private static int CountDoorsWithId(Scene scene, string doorId)
    {
        return scene.GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<LevelDoor>(true))
            .Count(candidate => string.Equals(candidate.DoorId, doorId, StringComparison.Ordinal));
    }

    private static bool SynchronizeGeneratedIds(LevelDoor door, SceneFlowCatalog catalog, MapDefinition sourceMap)
    {
        var serializedDoor = new SerializedObject(door);
        var doorRoleProperty = serializedDoor.FindProperty("doorRole");
        var targetDoorRole = (DoorEndpointRole)serializedDoor.FindProperty("targetDoorRole").enumValueIndex;
        var changed = false;

        if (DoorIdGenerationPolicy.GetKind(door) == DoorIdGenerationKind.LevelEntryDoor &&
            doorRoleProperty.enumValueIndex != (int)DoorEndpointRole.Entry)
        {
            doorRoleProperty.enumValueIndex = (int)DoorEndpointRole.Entry;
            changed = true;
        }

        if (DoorIdGenerationPolicy.TryGetGeneratedDoorId(door, catalog, sourceMap, out var generatedDoorId, out _))
        {
            var doorId = serializedDoor.FindProperty("doorId");
            if (!string.Equals(doorId.stringValue, generatedDoorId, StringComparison.Ordinal))
            {
                doorId.stringValue = generatedDoorId;
                changed = true;
            }
        }

        var targetMapId = serializedDoor.FindProperty("targetMapId").stringValue;
        if (LevelDoor.TryGetGeneratedDoorId(targetMapId, targetDoorRole, out var generatedTargetDoorId))
        {
            var targetDoorId = serializedDoor.FindProperty("targetDoorId");
            if (!string.Equals(targetDoorId.stringValue, generatedTargetDoorId, StringComparison.Ordinal))
            {
                targetDoorId.stringValue = generatedTargetDoorId;
                changed = true;
            }
        }

        if (!changed)
        {
            return false;
        }

        Undo.RecordObject(door, "Synchronize Generated Door IDs");
        serializedDoor.ApplyModifiedProperties();
        EditorUtility.SetDirty(door);
        return true;
    }
}
