using System.Linq;
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(VariableWidthOneWayPlatform))]
public sealed class VariableWidthOneWayPlatformEditor : Editor
{
    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        var widthProperty = serializedObject.FindProperty("width");
        var visualRootProperty = serializedObject.FindProperty("visualRoot");
        var skinsProperty = serializedObject.FindProperty("skins");
        var skinIndexProperty = serializedObject.FindProperty("skinIndex");
        var randomSeedProperty = serializedObject.FindProperty("randomSeed");
        var sortingLayerNameProperty = serializedObject.FindProperty("sortingLayerName");
        var sortingOrderProperty = serializedObject.FindProperty("sortingOrder");
        var segmentOverlapXProperty = serializedObject.FindProperty("segmentOverlapX");
        var surfaceYProperty = serializedObject.FindProperty("surfaceY");
        var leftSurfaceStartXProperty = serializedObject.FindProperty("leftSurfaceStartX");
        var leftSurfaceEndXProperty = serializedObject.FindProperty("leftSurfaceEndX");
        var middleSurfaceStartXProperty = serializedObject.FindProperty("middleSurfaceStartX");
        var middleSurfaceEndXProperty = serializedObject.FindProperty("middleSurfaceEndX");
        var rightSurfaceStartXProperty = serializedObject.FindProperty("rightSurfaceStartX");
        var rightSurfaceEndXProperty = serializedObject.FindProperty("rightSurfaceEndX");
        var edgeBevelWidthProperty = serializedObject.FindProperty("edgeBevelWidth");
        var edgeBevelDropProperty = serializedObject.FindProperty("edgeBevelDrop");

        EditorGUI.BeginChangeCheck();

        EditorGUILayout.PropertyField(widthProperty);
        DrawSkinPopup(skinsProperty, skinIndexProperty);
        EditorGUILayout.PropertyField(randomSeedProperty);

        EditorGUILayout.Space();
        EditorGUILayout.PropertyField(visualRootProperty);
        DrawSortingLayerPopup(sortingLayerNameProperty);
        EditorGUILayout.PropertyField(sortingOrderProperty);
        EditorGUILayout.PropertyField(segmentOverlapXProperty, new GUIContent("Segment Overlap (Pixels)"));
        EditorGUILayout.PropertyField(surfaceYProperty, new GUIContent("Surface Y (Pixels)"));
        EditorGUILayout.PropertyField(leftSurfaceStartXProperty, new GUIContent("Left Surface Start (Pixels)"));
        EditorGUILayout.PropertyField(leftSurfaceEndXProperty, new GUIContent("Left Surface End (Pixels)"));
        EditorGUILayout.PropertyField(middleSurfaceStartXProperty, new GUIContent("Middle Surface Start (Pixels)"));
        EditorGUILayout.PropertyField(middleSurfaceEndXProperty, new GUIContent("Middle Surface End (Pixels)"));
        EditorGUILayout.PropertyField(rightSurfaceStartXProperty, new GUIContent("Right Surface Start (Pixels)"));
        EditorGUILayout.PropertyField(rightSurfaceEndXProperty, new GUIContent("Right Surface End (Pixels)"));
        EditorGUILayout.PropertyField(edgeBevelWidthProperty, new GUIContent("Edge Bevel Width (Pixels)"));
        EditorGUILayout.PropertyField(edgeBevelDropProperty, new GUIContent("Edge Bevel Drop (Pixels)"));

        EditorGUILayout.Space();
        EditorGUILayout.PropertyField(skinsProperty, true);

        if (EditorGUI.EndChangeCheck())
        {
            RegisterUndoForTargets("Edit One-Way Platform");
            serializedObject.ApplyModifiedProperties();
            RebuildTargets();
        }
        else
        {
            serializedObject.ApplyModifiedProperties();
        }

        EditorGUILayout.Space();

        using (new EditorGUI.DisabledScope(Application.isPlaying))
        {
            if (GUILayout.Button("Rebuild Platform"))
            {
                RegisterUndoForTargets("Rebuild One-Way Platform");
                RebuildTargets();
            }

            if (GUILayout.Button("Regenerate Variants"))
            {
                RegisterUndoForTargets("Regenerate One-Way Platform Variants");
                foreach (var currentTarget in targets)
                {
                    if (currentTarget is VariableWidthOneWayPlatform platform)
                    {
                        platform.RegenerateVariants();
                        EditorUtility.SetDirty(platform);
                        EditorUtility.SetDirty(platform.gameObject);
                    }
                }
            }
        }
    }

    private static void DrawSkinPopup(SerializedProperty skinsProperty, SerializedProperty skinIndexProperty)
    {
        if (skinsProperty.arraySize <= 0)
        {
            EditorGUILayout.PropertyField(skinIndexProperty, new GUIContent("Skin"));
            return;
        }

        var options = new string[skinsProperty.arraySize];
        for (var i = 0; i < skinsProperty.arraySize; i++)
        {
            var element = skinsProperty.GetArrayElementAtIndex(i);
            var nameProperty = element.FindPropertyRelative("name");
            options[i] = string.IsNullOrWhiteSpace(nameProperty.stringValue)
                ? $"Skin {i + 1:00}"
                : nameProperty.stringValue;
        }

        var clampedIndex = Mathf.Clamp(skinIndexProperty.intValue, 0, options.Length - 1);
        skinIndexProperty.intValue = EditorGUILayout.Popup("Skin", clampedIndex, options);
    }

    private static void DrawSortingLayerPopup(SerializedProperty sortingLayerNameProperty)
    {
        var sortingLayers = SortingLayer.layers;
        if (sortingLayers == null || sortingLayers.Length == 0)
        {
            EditorGUILayout.PropertyField(sortingLayerNameProperty, new GUIContent("Sorting Layer"));
            return;
        }

        var selectedIndex = 0;
        for (var i = 0; i < sortingLayers.Length; i++)
        {
            if (sortingLayers[i].name != sortingLayerNameProperty.stringValue)
            {
                continue;
            }

            selectedIndex = i;
            break;
        }

        var layerNames = sortingLayers.Select(layer => layer.name).ToArray();
        var newIndex = EditorGUILayout.Popup("Sorting Layer", selectedIndex, layerNames);
        sortingLayerNameProperty.stringValue = layerNames[Mathf.Clamp(newIndex, 0, layerNames.Length - 1)];
    }

    private void RegisterUndoForTargets(string undoName)
    {
        foreach (var currentTarget in targets)
        {
            if (currentTarget is not VariableWidthOneWayPlatform platform)
            {
                continue;
            }

            Undo.RegisterFullObjectHierarchyUndo(platform.gameObject, undoName);
        }
    }

    private void RebuildTargets()
    {
        foreach (var currentTarget in targets)
        {
            if (currentTarget is not VariableWidthOneWayPlatform platform)
            {
                continue;
            }

            platform.Rebuild();
            EditorUtility.SetDirty(platform);
            EditorUtility.SetDirty(platform.gameObject);
        }
    }
}

public static class VariableWidthOneWayPlatformPrefabUpdater
{
    private const string PrefabPath = "Assets/Common/Prefabs/Environment/OneWayPlatform.prefab";

    public static void RebuildPrefabAsset()
    {
        AssetDatabase.Refresh();
        var prefabRoot = PrefabUtility.LoadPrefabContents(PrefabPath);
        try
        {
            var platform = prefabRoot.GetComponent<VariableWidthOneWayPlatform>();
            if (platform == null)
            {
                throw new System.InvalidOperationException("VariableWidthOneWayPlatform component is missing.");
            }

            platform.Rebuild();
            EditorUtility.SetDirty(platform);
            EditorUtility.SetDirty(prefabRoot);
            PrefabUtility.SaveAsPrefabAsset(prefabRoot, PrefabPath);
            AssetDatabase.SaveAssets();
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(prefabRoot);
        }
    }
}
