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

        EditorGUILayout.PropertyField(widthProperty);
        DrawSkinPopup(skinsProperty, skinIndexProperty);
        EditorGUILayout.PropertyField(randomSeedProperty);

        EditorGUILayout.Space();
        EditorGUILayout.PropertyField(visualRootProperty);
        EditorGUILayout.PropertyField(sortingLayerNameProperty);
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

        serializedObject.ApplyModifiedProperties();

        EditorGUILayout.Space();

        using (new EditorGUI.DisabledScope(Application.isPlaying))
        {
            if (GUILayout.Button("Rebuild Platform"))
            {
                var platform = (VariableWidthOneWayPlatform)target;
                Undo.RegisterFullObjectHierarchyUndo(platform.gameObject, "Rebuild Platform");
                platform.Rebuild();
                EditorUtility.SetDirty(platform);
                EditorUtility.SetDirty(platform.gameObject);
            }

            if (GUILayout.Button("Regenerate Variants"))
            {
                var platform = (VariableWidthOneWayPlatform)target;
                Undo.RegisterFullObjectHierarchyUndo(platform.gameObject, "Regenerate Platform Variants");
                platform.RegenerateVariants();
                EditorUtility.SetDirty(platform);
                EditorUtility.SetDirty(platform.gameObject);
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
}

public static class VariableWidthOneWayPlatformPrefabUpdater
{
    private const string PrefabPath = "Assets/Common/Prefabs/Environment/VariableWidthOneWayPlatform.prefab";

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
