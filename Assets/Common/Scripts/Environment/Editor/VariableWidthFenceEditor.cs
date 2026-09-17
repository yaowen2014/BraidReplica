using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(VariableWidthFence))]
public sealed class VariableWidthFenceEditor : Editor
{
    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        EditorGUI.BeginChangeCheck();
        DrawPropertiesExcluding(serializedObject, "m_Script");

        if (EditorGUI.EndChangeCheck())
        {
            RegisterUndoForTargets("Edit Variable Width Fence");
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
            if (GUILayout.Button("Rebuild Fence"))
            {
                RegisterUndoForTargets("Rebuild Variable Width Fence");
                RebuildTargets();
            }
        }
    }

    private void RegisterUndoForTargets(string undoName)
    {
        foreach (var currentTarget in targets)
        {
            if (currentTarget is VariableWidthFence fence)
            {
                Undo.RegisterFullObjectHierarchyUndo(fence.gameObject, undoName);
            }
        }
    }

    private void RebuildTargets()
    {
        foreach (var currentTarget in targets)
        {
            if (currentTarget is not VariableWidthFence fence)
            {
                continue;
            }

            fence.Rebuild();
            EditorUtility.SetDirty(fence);
            EditorUtility.SetDirty(fence.gameObject);
        }
    }
}
