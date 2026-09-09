#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

[CustomPropertyDrawer(typeof(FragmentDefinition))]
public sealed class FragmentDefinitionDrawer : PropertyDrawer
{
    private const string DefaultCatalogAssetPath = "Assets/Common/Resources/SceneFlow/SceneFlowCatalog.asset";
    private const float VerticalSpacing = 2f;

    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        EditorGUI.BeginProperty(position, label, property);

        var fragmentIdProperty = property.FindPropertyRelative("fragmentId");
        var worldIdProperty = property.FindPropertyRelative("worldId");
        var mapIdProperty = property.FindPropertyRelative("mapId");
        var orderInMapProperty = property.FindPropertyRelative("orderInMap");
        var uncollectedSpriteProperty = property.FindPropertyRelative("uncollectedSprite");
        var collectedSpriteProperty = property.FindPropertyRelative("collectedSprite");
        var catalog = AssetDatabase.LoadAssetAtPath<SceneFlowCatalog>(DefaultCatalogAssetPath);

        var row = new Rect(position.x, position.y, position.width, EditorGUIUtility.singleLineHeight);
        EditorGUI.PropertyField(row, fragmentIdProperty, new GUIContent("Fragment ID"));
        row.y += EditorGUIUtility.singleLineHeight + VerticalSpacing;

        if (catalog == null)
        {
            var helpRect = new Rect(row.x, row.y, row.width, EditorGUIUtility.singleLineHeight * 2f);
            EditorGUI.HelpBox(helpRect, "Missing SceneFlowCatalog. Fragment maps cannot be configured until it is restored.", MessageType.Error);
            row.y += helpRect.height + VerticalSpacing;
            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUI.PropertyField(row, mapIdProperty, new GUIContent("Map"));
            }
            row.y += EditorGUIUtility.singleLineHeight + VerticalSpacing;
        }
        else
        {
            DrawMapSelector(row, catalog, mapIdProperty, worldIdProperty);
            row.y += EditorGUIUtility.singleLineHeight + VerticalSpacing;

            var currentMapId = mapIdProperty.stringValue?.Trim() ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(currentMapId) && !catalog.TryGetMap(currentMapId, out _))
            {
                var helpRect = new Rect(row.x, row.y, row.width, EditorGUIUtility.singleLineHeight * 2f);
                EditorGUI.HelpBox(helpRect, $"MapId '{currentMapId}' is not present in SceneFlowCatalog. Select a valid map to repair this entry.", MessageType.Error);
                row.y += helpRect.height + VerticalSpacing;
            }
        }

        using (new EditorGUI.DisabledScope(true))
        {
            EditorGUI.PropertyField(row, worldIdProperty, new GUIContent("World ID (derived)"));
        }
        row.y += EditorGUIUtility.singleLineHeight + VerticalSpacing;
        EditorGUI.PropertyField(row, orderInMapProperty, new GUIContent("Order In Map"));
        row.y += EditorGUIUtility.singleLineHeight + VerticalSpacing;
        EditorGUI.PropertyField(row, uncollectedSpriteProperty, new GUIContent("Uncollected Sprite"));
        row.y += EditorGUIUtility.singleLineHeight + VerticalSpacing;
        EditorGUI.PropertyField(row, collectedSpriteProperty, new GUIContent("Collected Sprite"));

        EditorGUI.EndProperty();
    }

    public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
    {
        var lineCount = 6;
        var catalog = AssetDatabase.LoadAssetAtPath<SceneFlowCatalog>(DefaultCatalogAssetPath);
        var mapIdProperty = property.FindPropertyRelative("mapId");
        if (catalog == null ||
            (!string.IsNullOrWhiteSpace(mapIdProperty.stringValue) && !catalog.TryGetMap(mapIdProperty.stringValue, out _)))
        {
            lineCount += 2;
        }

        return lineCount * (EditorGUIUtility.singleLineHeight + VerticalSpacing) - VerticalSpacing;
    }

    private static void DrawMapSelector(
        Rect position,
        SceneFlowCatalog catalog,
        SerializedProperty mapIdProperty,
        SerializedProperty worldIdProperty)
    {
        var maps = catalog.Maps
            .Where(map => map != null && !string.IsNullOrWhiteSpace(map.MapId) && map.WorldId > 0)
            .OrderBy(map => map.WorldId)
            .ThenBy(map => map.MapType)
            .ThenBy(map => map.MapId, System.StringComparer.Ordinal)
            .ToList();
        var values = new List<string> { string.Empty };
        var labels = new List<string> { "<Unassigned>" };
        for (var index = 0; index < maps.Count; index++)
        {
            var map = maps[index];
            values.Add(map.MapId);
            labels.Add($"{map.MapId} (World {map.WorldId}, {map.MapType})");
        }

        var currentMapId = mapIdProperty.stringValue?.Trim() ?? string.Empty;
        var selectedIndex = values.IndexOf(currentMapId);
        if (selectedIndex < 0)
        {
            values.Add(currentMapId);
            labels.Add($"<Invalid current value: {currentMapId}>");
            selectedIndex = values.Count - 1;
        }

        EditorGUI.BeginChangeCheck();
        var nextIndex = EditorGUI.Popup(position, "Map", selectedIndex, labels.ToArray());
        if (!EditorGUI.EndChangeCheck())
        {
            return;
        }

        var nextMapId = values[nextIndex];
        mapIdProperty.stringValue = nextMapId;
        if (catalog.TryGetMap(nextMapId, out var selectedMap))
        {
            worldIdProperty.intValue = selectedMap.WorldId;
        }
        else if (string.IsNullOrWhiteSpace(nextMapId))
        {
            worldIdProperty.intValue = 0;
        }
    }
}
#endif
