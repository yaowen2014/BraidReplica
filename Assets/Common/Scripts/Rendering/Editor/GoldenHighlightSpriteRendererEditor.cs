using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(GoldenHighlightSpriteRenderer))]
public sealed class GoldenHighlightSpriteRendererEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawInspector("Edit Golden Highlight", "Apply Highlight Material");
    }

    private void DrawInspector(string editUndoName, string applyUndoName)
    {
        serializedObject.Update();
        EditorGUI.BeginChangeCheck();
        DrawPropertiesExcluding(serializedObject, "m_Script");
        if (EditorGUI.EndChangeCheck())
        {
            RegisterUndo(editUndoName);
            serializedObject.ApplyModifiedProperties();
            RefreshTargets();
        }
        else
        {
            serializedObject.ApplyModifiedProperties();
        }

        using (new EditorGUI.DisabledScope(Application.isPlaying))
        {
            if (GUILayout.Button(applyUndoName))
            {
                RegisterUndo(applyUndoName);
                ApplyMaterials();
            }
        }
    }

    private void RegisterUndo(string undoName)
    {
        foreach (var currentTarget in targets)
        {
            if (currentTarget is GoldenHighlightSpriteRenderer effect)
            {
                Undo.RegisterFullObjectHierarchyUndo(effect.gameObject, undoName);
            }
        }
    }

    private void RefreshTargets()
    {
        foreach (var currentTarget in targets)
        {
            if (currentTarget is GoldenHighlightSpriteRenderer effect)
            {
                effect.Refresh();
            }
        }
    }

    private void ApplyMaterials()
    {
        foreach (var currentTarget in targets)
        {
            if (currentTarget is not GoldenHighlightSpriteRenderer effect)
            {
                continue;
            }

            effect.ApplyConfiguredMaterial();
            EditorUtility.SetDirty(effect);
            EditorUtility.SetDirty(effect.gameObject);
        }
    }
}
