using UnityEditor;
using UnityEngine;

[CustomPropertyDrawer(typeof(SceneReference))]
public sealed class SceneReferenceDrawer : PropertyDrawer
{
    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        var sceneAssetProperty = property.FindPropertyRelative("sceneAsset");
        var scenePathProperty = property.FindPropertyRelative("scenePath");
        var sceneAsset = sceneAssetProperty?.objectReferenceValue as SceneAsset;

        if (sceneAsset == null && scenePathProperty != null && !string.IsNullOrWhiteSpace(scenePathProperty.stringValue))
        {
            sceneAsset = AssetDatabase.LoadAssetAtPath<SceneAsset>(scenePathProperty.stringValue);
        }

        EditorGUI.BeginProperty(position, label, property);
        EditorGUI.BeginChangeCheck();
        var selectedAsset = EditorGUI.ObjectField(position, label, sceneAsset, typeof(SceneAsset), false) as SceneAsset;
        if (EditorGUI.EndChangeCheck())
        {
            sceneAssetProperty.objectReferenceValue = selectedAsset;
            scenePathProperty.stringValue = selectedAsset == null
                ? string.Empty
                : AssetDatabase.GetAssetPath(selectedAsset);
        }

        EditorGUI.EndProperty();
    }
}
