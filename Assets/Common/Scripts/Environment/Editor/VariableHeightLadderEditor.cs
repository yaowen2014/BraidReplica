using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(VariableHeightLadder))]
public sealed class VariableHeightLadderEditor : Editor
{
    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        var heightProperty = serializedObject.FindProperty("height");
        var visualRootProperty = serializedObject.FindProperty("visualRoot");
        var skinsProperty = serializedObject.FindProperty("skins");
        var skinIndexProperty = serializedObject.FindProperty("skinIndex");
        var randomSeedProperty = serializedObject.FindProperty("randomSeed");
        var climbZoneWidthProperty = serializedObject.FindProperty("climbZoneWidth");
        var climbZoneOffsetProperty = serializedObject.FindProperty("climbZoneOffset");
        var boxColliderTopOffsetProperty = serializedObject.FindProperty("boxColliderTopOffset");
        var sortingLayerNameProperty = serializedObject.FindProperty("sortingLayerName");
        var sortingOrderProperty = serializedObject.FindProperty("sortingOrder");

        EditorGUILayout.PropertyField(heightProperty);
        DrawSkinPopup(skinsProperty, skinIndexProperty);
        EditorGUILayout.PropertyField(randomSeedProperty);

        EditorGUILayout.Space();
        EditorGUILayout.PropertyField(visualRootProperty);
        EditorGUILayout.PropertyField(climbZoneWidthProperty);
        EditorGUILayout.PropertyField(climbZoneOffsetProperty);
        EditorGUILayout.PropertyField(boxColliderTopOffsetProperty, new GUIContent("Box Collider Top Offset"));
        EditorGUILayout.PropertyField(sortingLayerNameProperty);
        EditorGUILayout.PropertyField(sortingOrderProperty);

        EditorGUILayout.Space();
        EditorGUILayout.PropertyField(skinsProperty, true);

        serializedObject.ApplyModifiedProperties();

        EditorGUILayout.Space();

        using (new EditorGUI.DisabledScope(Application.isPlaying))
        {
            if (GUILayout.Button("Rebuild Ladder"))
            {
                var ladder = (VariableHeightLadder)target;
                Undo.RegisterFullObjectHierarchyUndo(ladder.gameObject, "Rebuild Ladder");
                ladder.Rebuild();
                EditorUtility.SetDirty(ladder);
                EditorUtility.SetDirty(ladder.gameObject);
            }

            if (GUILayout.Button("Regenerate Variants"))
            {
                var ladder = (VariableHeightLadder)target;
                Undo.RegisterFullObjectHierarchyUndo(ladder.gameObject, "Regenerate Ladder Variants");
                ladder.RegenerateVariants();
                EditorUtility.SetDirty(ladder);
                EditorUtility.SetDirty(ladder.gameObject);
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
