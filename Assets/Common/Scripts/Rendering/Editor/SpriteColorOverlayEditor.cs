using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(SpriteColorOverlay))]
public sealed class SpriteColorOverlayEditor : Editor
{
    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        EditorGUI.BeginChangeCheck();
        DrawPropertiesExcluding(serializedObject, "m_Script");
        if (EditorGUI.EndChangeCheck())
        {
            RegisterUndo("Edit Sprite Color Overlay");
            serializedObject.ApplyModifiedProperties();
            RefreshTargets();
        }
        else
        {
            serializedObject.ApplyModifiedProperties();
        }

        using (new EditorGUI.DisabledScope(Application.isPlaying))
        {
            if (GUILayout.Button("Apply Overlay Material"))
            {
                RegisterUndo("Apply Overlay Material");
                ApplyMaterials();
            }
        }
    }

    private void RegisterUndo(string undoName)
    {
        foreach (var currentTarget in targets)
        {
            if (currentTarget is SpriteColorOverlay effect)
            {
                Undo.RegisterFullObjectHierarchyUndo(effect.gameObject, undoName);
            }
        }
    }

    private void RefreshTargets()
    {
        foreach (var currentTarget in targets)
        {
            if (currentTarget is SpriteColorOverlay effect)
            {
                effect.Refresh();
            }
        }
    }

    private void ApplyMaterials()
    {
        foreach (var currentTarget in targets)
        {
            if (currentTarget is not SpriteColorOverlay effect)
            {
                continue;
            }

            effect.ApplyConfiguredMaterial();
            EditorUtility.SetDirty(effect);
            EditorUtility.SetDirty(effect.gameObject);
        }
    }
}
