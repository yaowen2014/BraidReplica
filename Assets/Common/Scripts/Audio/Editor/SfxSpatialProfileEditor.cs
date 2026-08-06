using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(SfxSpatialProfile))]
public sealed class SfxSpatialProfileEditor : Editor
{
    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        EditorGUILayout.PropertyField(serializedObject.FindProperty("spatialBlend"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("rolloffMode"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("minDistance"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("maxDistance"));

        var rolloffMode = (AudioRolloffMode)serializedObject.FindProperty("rolloffMode").enumValueIndex;
        if (rolloffMode == AudioRolloffMode.Custom)
        {
            EditorGUILayout.Space();
            EditorGUILayout.PropertyField(serializedObject.FindProperty("volumeRolloff"));
            EditorGUILayout.HelpBox(
                "Curve X maps Min Distance to Max Distance; curve Y is the volume multiplier. " +
                "Use a final key of (1, 0) to make the sound silent at Max Distance.",
                MessageType.Info);
        }

        serializedObject.ApplyModifiedProperties();
    }
}
