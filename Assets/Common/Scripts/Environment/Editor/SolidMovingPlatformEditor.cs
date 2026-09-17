using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(SolidMovingPlatform))]
public sealed class SolidMovingPlatformEditor : Editor
{
    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        EditorGUI.BeginChangeCheck();

        var movementAxisProperty = serializedObject.FindProperty("movementAxis");
        var defaultHorizontalDirectionProperty = serializedObject.FindProperty("defaultHorizontalDirection");
        var defaultVerticalDirectionProperty = serializedObject.FindProperty("defaultVerticalDirection");
        var moveSpeedProperty = serializedObject.FindProperty("moveSpeed");

        EditorGUILayout.PropertyField(movementAxisProperty);
        if ((SolidMovingPlatform.MovementAxis)movementAxisProperty.enumValueIndex == SolidMovingPlatform.MovementAxis.Horizontal)
        {
            EditorGUILayout.PropertyField(defaultHorizontalDirectionProperty, new GUIContent("Default Direction"));
        }
        else
        {
            EditorGUILayout.PropertyField(defaultVerticalDirectionProperty, new GUIContent("Default Direction"));
        }

        if (((SolidMovingPlatform)target).UsesVerticalVisualLayout)
        {
            DrawVerticalVisualSection();
        }
        else
        {
            DrawHorizontalVisualSection();
        }

        EditorGUILayout.PropertyField(moveSpeedProperty);

        if (EditorGUI.EndChangeCheck())
        {
            RegisterUndoForTargets("Edit Solid Moving Platform");
            serializedObject.ApplyModifiedProperties();
            RebuildTargets();
        }
        else
        {
            serializedObject.ApplyModifiedProperties();
        }

        if (GUILayout.Button("Rebuild Visuals"))
        {
            RegisterUndoForTargets("Rebuild Solid Moving Platform Visuals");
            RebuildTargets();
        }
    }

    private void RegisterUndoForTargets(string undoName)
    {
        foreach (var targetObject in targets)
        {
            if (targetObject is SolidMovingPlatform platform)
            {
                Undo.RegisterFullObjectHierarchyUndo(platform.gameObject, undoName);
            }
        }
    }

    private void RebuildTargets()
    {
        foreach (var targetObject in targets)
        {
            if (targetObject is not SolidMovingPlatform platform)
            {
                continue;
            }

            platform.RebuildVisuals();
            EditorUtility.SetDirty(platform);
            EditorUtility.SetDirty(platform.gameObject);
        }
    }

    private void DrawHorizontalVisualSection()
    {
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Horizontal Visuals", EditorStyles.boldLabel);
        EditorGUILayout.PropertyField(serializedObject.FindProperty("horizontalMiddleWidth"), new GUIContent("Middle Width"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("horizontalColliderHeight"), new GUIContent("Collider Height"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("horizontalTopRowY"), new GUIContent("Top Row Y"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("horizontalBottomRowY"), new GUIContent("Bottom Row Y"));

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Top Sprites", EditorStyles.miniBoldLabel);
        EditorGUILayout.PropertyField(serializedObject.FindProperty("horizontalTopLeftSprite"), new GUIContent("Left"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("horizontalTopMiddleSprite"), new GUIContent("Middle"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("horizontalTopRightSprite"), new GUIContent("Right"));

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Bottom Sprites", EditorStyles.miniBoldLabel);
        EditorGUILayout.PropertyField(serializedObject.FindProperty("horizontalBottomLeftSprite"), new GUIContent("Left"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("horizontalBottomMiddleSprite"), new GUIContent("Middle"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("horizontalBottomRightSprite"), new GUIContent("Right"));
    }

    private void DrawVerticalVisualSection()
    {
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Vertical Visuals", EditorStyles.boldLabel);
        EditorGUILayout.PropertyField(serializedObject.FindProperty("verticalHeightPreset"), new GUIContent("Height Preset"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("verticalMiddleWidth"), new GUIContent("Middle Width"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("verticalAppearanceSeed"), new GUIContent("Appearance Seed"));

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Vertical Sprites", EditorStyles.miniBoldLabel);
        EditorGUILayout.PropertyField(serializedObject.FindProperty("verticalTopLeftSprite"), new GUIContent("Top Left"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("verticalTopRightSprite"), new GUIContent("Top Right"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("verticalMiddleLeftSprite"), new GUIContent("Middle Left"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("verticalMiddleRightSprite"), new GUIContent("Middle Right"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("verticalBottomLeftSprite"), new GUIContent("Bottom Left"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("verticalBottomRightSprite"), new GUIContent("Bottom Right"));

        EditorGUILayout.Space();
        EditorGUILayout.PropertyField(serializedObject.FindProperty("verticalMetalMaskSprite"), new GUIContent("Metal Mask"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("verticalMetalMaterial"), new GUIContent("Metal Material"));
    }
}
