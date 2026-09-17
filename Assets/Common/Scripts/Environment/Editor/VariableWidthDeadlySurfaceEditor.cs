using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(VariableWidthDeadlySurface))]
public sealed class VariableWidthDeadlySurfaceEditor : Editor
{
    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        EditorGUI.BeginChangeCheck();
        DrawPropertiesExcluding(serializedObject, "m_Script");

        if (EditorGUI.EndChangeCheck())
        {
            RegisterUndoForTargets("Edit Variable Width Deadly Surface");
            serializedObject.ApplyModifiedProperties();
            if (!Application.isPlaying)
            {
                RebuildTargets();
            }
        }
        else
        {
            serializedObject.ApplyModifiedProperties();
        }

        EditorGUILayout.Space();
        using (new EditorGUI.DisabledScope(Application.isPlaying))
        {
            if (GUILayout.Button("Rebuild Deadly Surface"))
            {
                RegisterUndoForTargets("Rebuild Variable Width Deadly Surface");
                RebuildTargets();
            }

            if (GUILayout.Button("Regenerate Middle Flips"))
            {
                RegisterUndoForTargets("Regenerate Deadly Surface Middle Flips");
                foreach (var currentTarget in targets)
                {
                    if (currentTarget is VariableWidthDeadlySurface surface)
                    {
                        surface.RegenerateMiddleFlips();
                        EditorUtility.SetDirty(surface);
                        EditorUtility.SetDirty(surface.gameObject);
                    }
                }
            }
        }
    }

    private void RegisterUndoForTargets(string undoName)
    {
        foreach (var currentTarget in targets)
        {
            if (currentTarget is VariableWidthDeadlySurface surface)
            {
                Undo.RegisterFullObjectHierarchyUndo(surface.gameObject, undoName);
            }
        }
    }

    private void RebuildTargets()
    {
        foreach (var currentTarget in targets)
        {
            if (currentTarget is not VariableWidthDeadlySurface surface)
            {
                continue;
            }

            surface.Rebuild();
            EditorUtility.SetDirty(surface);
            EditorUtility.SetDirty(surface.gameObject);
        }
    }
}
