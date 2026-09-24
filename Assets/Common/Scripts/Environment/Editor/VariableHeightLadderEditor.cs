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
        var climbZoneTopOverflowProperty = serializedObject.FindProperty("climbZoneTopOverflow");
        var sortingLayerNameProperty = serializedObject.FindProperty("sortingLayerName");
        var sortingOrderProperty = serializedObject.FindProperty("sortingOrder");
        var bottomToMiddleOverlapProperty = serializedObject.FindProperty("bottomToMiddleOverlap");
        var middleToMiddleOverlapProperty = serializedObject.FindProperty("middleToMiddleOverlap");
        var middleToTopOverlapProperty = serializedObject.FindProperty("middleToTopOverlap");

        EditorGUI.BeginChangeCheck();

        EditorGUILayout.PropertyField(heightProperty);
        DrawSkinPopup(skinsProperty, skinIndexProperty);
        EditorGUILayout.PropertyField(randomSeedProperty);

        EditorGUILayout.Space();
        EditorGUILayout.PropertyField(visualRootProperty);
        EditorGUILayout.PropertyField(climbZoneWidthProperty);
        EditorGUILayout.PropertyField(climbZoneOffsetProperty);
        EditorGUILayout.PropertyField(climbZoneTopOverflowProperty, new GUIContent("Climb Zone Top Overflow"));
        EditorGUILayout.PropertyField(sortingLayerNameProperty);
        EditorGUILayout.PropertyField(sortingOrderProperty);

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Segment Overlap (vertical, world units)", EditorStyles.boldLabel);
        EditorGUILayout.PropertyField(bottomToMiddleOverlapProperty, new GUIContent("Bottom -> Middle"));
        EditorGUILayout.PropertyField(middleToMiddleOverlapProperty, new GUIContent("Middle -> Middle"));
        EditorGUILayout.PropertyField(middleToTopOverlapProperty, new GUIContent("Middle -> Top"));
        EditorGUILayout.HelpBox(
            "上段向下压入下段的距离，用于消除分段接缝的空隙。默认 0，保持既有外观。",
            MessageType.None);

        EditorGUILayout.Space();
        EditorGUILayout.PropertyField(skinsProperty, true);

        if (EditorGUI.EndChangeCheck())
        {
            RegisterUndoForTargets("Edit Variable Height Ladder");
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
            if (GUILayout.Button("Rebuild Ladder"))
            {
                RegisterUndoForTargets("Rebuild Variable Height Ladder");
                RebuildTargets();
            }

            if (GUILayout.Button("Regenerate Variants"))
            {
                RegisterUndoForTargets("Regenerate Variable Height Ladder Variants");
                foreach (var currentTarget in targets)
                {
                    if (currentTarget is VariableHeightLadder ladder)
                    {
                        ladder.RegenerateVariants();
                        EditorUtility.SetDirty(ladder);
                        EditorUtility.SetDirty(ladder.gameObject);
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

    private void RegisterUndoForTargets(string undoName)
    {
        foreach (var currentTarget in targets)
        {
            if (currentTarget is VariableHeightLadder ladder)
            {
                Undo.RegisterFullObjectHierarchyUndo(ladder.gameObject, undoName);
            }
        }
    }

    private void RebuildTargets()
    {
        foreach (var currentTarget in targets)
        {
            if (currentTarget is not VariableHeightLadder ladder)
            {
                continue;
            }

            ladder.Rebuild();
            EditorUtility.SetDirty(ladder);
            EditorUtility.SetDirty(ladder.gameObject);
        }
    }
}
