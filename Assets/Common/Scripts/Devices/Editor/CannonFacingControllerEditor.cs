using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(CannonFacingController))]
public sealed class CannonFacingControllerEditor : Editor
{
    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        var facingDirectionProperty = serializedObject.FindProperty("facingDirection");

        EditorGUI.BeginChangeCheck();
        EditorGUILayout.PropertyField(facingDirectionProperty, new GUIContent("Facing Direction"));
        if (EditorGUI.EndChangeCheck())
        {
            RegisterUndoForTargets("Edit Cannon Facing");
            serializedObject.ApplyModifiedProperties();
            ApplyFacingToTargets();
        }
        else
        {
            serializedObject.ApplyModifiedProperties();
        }

        using (new EditorGUI.DisabledScope(Application.isPlaying))
        {
            if (GUILayout.Button("Apply Facing"))
            {
                RegisterUndoForTargets("Apply Cannon Facing");
                ApplyFacingToTargets();
            }
        }
    }

    private void RegisterUndoForTargets(string undoName)
    {
        foreach (var currentTarget in targets)
        {
            if (currentTarget is CannonFacingController controller)
            {
                Undo.RegisterFullObjectHierarchyUndo(controller.gameObject, undoName);
            }
        }
    }

    private void ApplyFacingToTargets()
    {
        foreach (var currentTarget in targets)
        {
            if (currentTarget is not CannonFacingController controller)
            {
                continue;
            }

            controller.ApplyFacing();
            EditorUtility.SetDirty(controller);
            EditorUtility.SetDirty(controller.gameObject);
        }
    }
}
