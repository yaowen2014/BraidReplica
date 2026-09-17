using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(TyndallLightShaft))]
public sealed class TyndallLightShaftEditor : Editor
{
    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        EditorGUI.BeginChangeCheck();
        DrawPropertiesExcluding(serializedObject, "m_Script");
        if (EditorGUI.EndChangeCheck())
        {
            RegisterUndo("Edit Tyndall Light Shaft");
            serializedObject.ApplyModifiedProperties();
            RefreshTargets();
        }
        else
        {
            serializedObject.ApplyModifiedProperties();
        }

        using (new EditorGUI.DisabledScope(Application.isPlaying))
        {
            if (GUILayout.Button("Apply Shaft Material"))
            {
                RegisterUndo("Apply Shaft Material");
                ApplyMaterials();
            }
        }
    }

    private void RegisterUndo(string undoName)
    {
        foreach (var currentTarget in targets)
        {
            if (currentTarget is TyndallLightShaft shaft)
            {
                Undo.RegisterFullObjectHierarchyUndo(shaft.gameObject, undoName);
            }
        }
    }

    private void RefreshTargets()
    {
        foreach (var currentTarget in targets)
        {
            if (currentTarget is TyndallLightShaft shaft)
            {
                shaft.Refresh();
            }
        }
    }

    private void ApplyMaterials()
    {
        foreach (var currentTarget in targets)
        {
            if (currentTarget is not TyndallLightShaft shaft)
            {
                continue;
            }

            shaft.ApplyConfiguredMaterial();
            EditorUtility.SetDirty(shaft);
            EditorUtility.SetDirty(shaft.gameObject);
        }
    }
}
