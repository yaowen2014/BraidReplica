using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(SolidMovingPlatform))]
public sealed class SolidMovingPlatformEditor : Editor
{
    public override void OnInspectorGUI()
    {
        serializedObject.Update();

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

        EditorGUILayout.PropertyField(moveSpeedProperty);
        serializedObject.ApplyModifiedProperties();
    }
}
