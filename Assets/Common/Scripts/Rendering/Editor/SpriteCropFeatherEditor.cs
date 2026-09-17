using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(SpriteCropFeather))]
public sealed class SpriteCropFeatherEditor : Editor
{
    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        EditorGUI.BeginChangeCheck();
        DrawPropertiesExcluding(serializedObject, "m_Script");
        if (EditorGUI.EndChangeCheck())
        {
            RegisterUndo("Edit Sprite Crop Feather");
            serializedObject.ApplyModifiedProperties();
            RefreshTargets();
        }
        else
        {
            serializedObject.ApplyModifiedProperties();
        }

        using (new EditorGUI.DisabledScope(Application.isPlaying))
        {
            if (GUILayout.Button("Apply Crop Material"))
            {
                RegisterUndo("Apply Crop Material");
                ApplyMaterials();
            }
        }
    }

    private void RegisterUndo(string undoName)
    {
        foreach (var currentTarget in targets)
        {
            if (currentTarget is SpriteCropFeather effect)
            {
                Undo.RegisterFullObjectHierarchyUndo(effect.gameObject, undoName);
            }
        }
    }

    private void RefreshTargets()
    {
        foreach (var currentTarget in targets)
        {
            if (currentTarget is SpriteCropFeather effect)
            {
                effect.Refresh();
            }
        }
    }

    private void ApplyMaterials()
    {
        foreach (var currentTarget in targets)
        {
            if (currentTarget is not SpriteCropFeather effect)
            {
                continue;
            }

            effect.ApplyConfiguredMaterial();
            EditorUtility.SetDirty(effect);
            EditorUtility.SetDirty(effect.gameObject);
        }
    }
}
