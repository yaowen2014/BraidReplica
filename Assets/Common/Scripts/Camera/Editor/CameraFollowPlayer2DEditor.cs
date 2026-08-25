using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(CameraFollowPlayer2D))]
[CanEditMultipleObjects]
public sealed class CameraFollowPlayer2DEditor : Editor
{
    private const string KeyframesPropertyName = "verticalBoundaryKeyframes";
    private const float MinimumKeyframeSpacing = 0.01f;
    private const float HandleSizeMultiplier = 0.09f;

    private int selectedKeyframeIndex = -1;

    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        var targetProperty = serializedObject.FindProperty("target");
        var leftBoundaryProperty = serializedObject.FindProperty("leftBoundaryX");
        var rightBoundaryProperty = serializedObject.FindProperty("rightBoundaryX");
        var keyframesProperty = serializedObject.FindProperty(KeyframesPropertyName);

        EditorGUI.BeginChangeCheck();
        EditorGUILayout.PropertyField(targetProperty);
        EditorGUILayout.PropertyField(leftBoundaryProperty);
        EditorGUILayout.PropertyField(rightBoundaryProperty);

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Vertical Boundary Keyframes", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "Scene view: click a point to select it, drag the selected point, Shift+click to insert, and press Delete to remove. " +
            "Y is the camera bottom boundary world coordinate.",
            MessageType.Info);

        var deleteIndex = DrawKeyframeList(keyframesProperty);
        if (EditorGUI.EndChangeCheck())
        {
            RecordAndApply("Edit Camera Vertical Boundary Keyframes");
        }

        if (deleteIndex >= 0)
        {
            DeleteKeyframe(deleteIndex);
        }

        EditorGUILayout.Space();
        if (GUILayout.Button("Add Keyframe"))
        {
            AppendKeyframe();
        }

        if (!HasStrictlyIncreasingX(keyframesProperty))
        {
            EditorGUILayout.HelpBox("Player X values must be strictly increasing. Dragging in Scene view enforces this automatically.", MessageType.Warning);
        }
    }

    private void OnSceneGUI()
    {
        if (target is not CameraFollowPlayer2D follow)
        {
            return;
        }

        if (follow.VerticalBoundaryKeyframeCount == 0)
        {
            DrawEmptyState();
            HandleInsertEvent(follow);
            return;
        }

        HandleInsertEvent(follow);
        if (Event.current.type == EventType.Used)
        {
            return;
        }

        DrawKeyframeCurve(follow);
        DrawKeyframeHandles(follow);
        HandleDeleteEvent(follow);
    }

    private int DrawKeyframeList(SerializedProperty keyframesProperty)
    {
        var deleteIndex = -1;
        for (var i = 0; i < keyframesProperty.arraySize; i++)
        {
            var keyframe = keyframesProperty.GetArrayElementAtIndex(i);
            var playerX = keyframe.FindPropertyRelative("playerX");
            var bottomY = keyframe.FindPropertyRelative("bottomY");

            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField($"#{i + 1}", GUILayout.Width(30f));
                EditorGUILayout.PropertyField(playerX, new GUIContent("Player X"));
                EditorGUILayout.PropertyField(bottomY, new GUIContent("Bottom Y"));
                if (GUILayout.Button("Remove", GUILayout.Width(64f)))
                {
                    deleteIndex = i;
                }
            }
        }

        return deleteIndex;
    }

    private void DrawEmptyState()
    {
        Handles.BeginGUI();
        GUILayout.BeginArea(new Rect(12f, 12f, 280f, 44f), EditorStyles.helpBox);
        GUILayout.Label("Shift+click in Scene view to add the first camera boundary keyframe.");
        GUILayout.EndArea();
        Handles.EndGUI();
    }

    private void DrawKeyframeCurve(CameraFollowPlayer2D follow)
    {
        if (follow.VerticalBoundaryKeyframeCount < 2)
        {
            return;
        }

        var points = new Vector3[follow.VerticalBoundaryKeyframeCount];
        for (var i = 0; i < follow.VerticalBoundaryKeyframeCount; i++)
        {
            points[i] = GetKeyframePosition(follow, i);
        }

        Handles.color = new Color(0.2f, 0.9f, 1f, 0.9f);
        Handles.DrawAAPolyLine(4f, points);
    }

    private void DrawKeyframeHandles(CameraFollowPlayer2D follow)
    {
        for (var i = 0; i < follow.VerticalBoundaryKeyframeCount; i++)
        {
            var position = GetKeyframePosition(follow, i);
            var handleSize = HandleUtility.GetHandleSize(position) * HandleSizeMultiplier;
            var isSelected = selectedKeyframeIndex == i;

            Handles.color = isSelected ? new Color(1f, 0.78f, 0.2f, 1f) : new Color(0.25f, 0.9f, 1f, 1f);
            if (!isSelected)
            {
                if (Handles.Button(position, Quaternion.identity, handleSize, handleSize, Handles.DotHandleCap))
                {
                    selectedKeyframeIndex = i;
                    Repaint();
                }

                Handles.Label(position + Vector3.up * (handleSize * 1.5f), $"#{i + 1} ({position.x:F2}, {position.y:F2})");
                continue;
            }

            EditorGUI.BeginChangeCheck();
            var movedPosition = Handles.FreeMoveHandle(position, handleSize, Vector3.zero, Handles.RectangleHandleCap);
            if (EditorGUI.EndChangeCheck())
            {
                MoveKeyframe(follow, i, movedPosition);
            }

            Handles.Label(position + Vector3.up * (handleSize * 1.5f), $"#{i + 1} ({position.x:F2}, {position.y:F2})  [Delete]");
        }
    }

    private void HandleInsertEvent(CameraFollowPlayer2D follow)
    {
        var currentEvent = Event.current;
        if (currentEvent.type != EventType.MouseDown || currentEvent.button != 0 || !currentEvent.shift || currentEvent.alt)
        {
            return;
        }

        var ray = HandleUtility.GUIPointToWorldRay(currentEvent.mousePosition);
        var plane = new Plane(Vector3.forward, Vector3.zero);
        if (!plane.Raycast(ray, out var distance))
        {
            return;
        }

        InsertKeyframe(follow, ray.GetPoint(distance));
        currentEvent.Use();
    }

    private void HandleDeleteEvent(CameraFollowPlayer2D follow)
    {
        if (selectedKeyframeIndex < 0 || selectedKeyframeIndex >= follow.VerticalBoundaryKeyframeCount)
        {
            return;
        }

        var currentEvent = Event.current;
        if (currentEvent.type != EventType.KeyDown ||
            (currentEvent.keyCode != KeyCode.Delete && currentEvent.keyCode != KeyCode.Backspace))
        {
            return;
        }

        DeleteKeyframe(follow, selectedKeyframeIndex);
        currentEvent.Use();
    }

    private void MoveKeyframe(CameraFollowPlayer2D follow, int index, Vector3 newPosition)
    {
        var minimumX = index > 0
            ? GetKeyframePosition(follow, index - 1).x + MinimumKeyframeSpacing
            : float.NegativeInfinity;
        var maximumX = index < follow.VerticalBoundaryKeyframeCount - 1
            ? GetKeyframePosition(follow, index + 1).x - MinimumKeyframeSpacing
            : float.PositiveInfinity;
        newPosition.x = Mathf.Clamp(newPosition.x, minimumX, maximumX);
        newPosition.z = 0f;

        Undo.RecordObject(follow, "Move Camera Vertical Boundary Keyframe");
        follow.SetVerticalBoundaryKeyframePosition(index, new Vector2(newPosition.x, newPosition.y));
        ApplyAndRecordPrefabOverride(follow);
        SceneView.RepaintAll();
    }

    private void InsertKeyframe(CameraFollowPlayer2D follow, Vector3 position)
    {
        var insertIndex = 0;
        while (insertIndex < follow.VerticalBoundaryKeyframeCount &&
               GetKeyframePosition(follow, insertIndex).x < position.x)
        {
            insertIndex++;
        }

        var previousX = insertIndex > 0
            ? GetKeyframePosition(follow, insertIndex - 1).x
            : float.NegativeInfinity;
        var nextX = insertIndex < follow.VerticalBoundaryKeyframeCount
            ? GetKeyframePosition(follow, insertIndex).x
            : float.PositiveInfinity;
        if (position.x <= previousX + MinimumKeyframeSpacing || position.x >= nextX - MinimumKeyframeSpacing)
        {
            return;
        }

        Undo.RecordObject(follow, "Add Camera Vertical Boundary Keyframe");
        follow.InsertVerticalBoundaryKeyframe(insertIndex, new Vector2(position.x, position.y));
        selectedKeyframeIndex = insertIndex;
        ApplyAndRecordPrefabOverride(follow);
        SceneView.RepaintAll();
    }

    private void AppendKeyframe()
    {
        serializedObject.Update();
        var keyframesProperty = serializedObject.FindProperty(KeyframesPropertyName);
        var position = keyframesProperty.arraySize == 0
            ? Vector3.zero
            : GetKeyframePosition(keyframesProperty.GetArrayElementAtIndex(keyframesProperty.arraySize - 1)) + Vector3.right * 10f;

        RecordUndo("Add Camera Vertical Boundary Keyframe");
        keyframesProperty.InsertArrayElementAtIndex(keyframesProperty.arraySize);
        SetKeyframePosition(keyframesProperty.GetArrayElementAtIndex(keyframesProperty.arraySize - 1), position);
        selectedKeyframeIndex = keyframesProperty.arraySize - 1;
        ApplyAndRecordPrefabOverrides();
        SceneView.RepaintAll();
    }

    private void DeleteKeyframe(int index)
    {
        serializedObject.Update();
        var keyframesProperty = serializedObject.FindProperty(KeyframesPropertyName);
        if (index < 0 || index >= keyframesProperty.arraySize)
        {
            return;
        }

        RecordUndo("Delete Camera Vertical Boundary Keyframe");
        keyframesProperty.DeleteArrayElementAtIndex(index);
        selectedKeyframeIndex = keyframesProperty.arraySize == 0
            ? -1
            : Mathf.Clamp(index, 0, keyframesProperty.arraySize - 1);
        ApplyAndRecordPrefabOverrides();
        SceneView.RepaintAll();
    }

    private void DeleteKeyframe(CameraFollowPlayer2D follow, int index)
    {
        if (index < 0 || index >= follow.VerticalBoundaryKeyframeCount)
        {
            return;
        }

        Undo.RecordObject(follow, "Delete Camera Vertical Boundary Keyframe");
        follow.RemoveVerticalBoundaryKeyframe(index);
        selectedKeyframeIndex = follow.VerticalBoundaryKeyframeCount == 0
            ? -1
            : Mathf.Clamp(index, 0, follow.VerticalBoundaryKeyframeCount - 1);
        ApplyAndRecordPrefabOverride(follow);
        SceneView.RepaintAll();
    }

    private bool HasStrictlyIncreasingX(SerializedProperty keyframesProperty)
    {
        var hasPrevious = false;
        var previousX = 0f;
        for (var i = 0; i < keyframesProperty.arraySize; i++)
        {
            var x = keyframesProperty.GetArrayElementAtIndex(i).FindPropertyRelative("playerX").floatValue;
            if (hasPrevious && x <= previousX)
            {
                return false;
            }

            previousX = x;
            hasPrevious = true;
        }

        return true;
    }

    private void RecordAndApply(string undoName)
    {
        RecordUndo(undoName);
        ApplyAndRecordPrefabOverrides();
        SceneView.RepaintAll();
    }

    private void RecordUndo(string undoName)
    {
        Undo.RecordObjects(targets, undoName);
    }

    private void ApplyAndRecordPrefabOverrides()
    {
        serializedObject.ApplyModifiedProperties();
        foreach (var currentTarget in targets)
        {
            if (currentTarget is not CameraFollowPlayer2D follow)
            {
                continue;
            }

            PrefabUtility.RecordPrefabInstancePropertyModifications(follow);
            EditorUtility.SetDirty(follow);
        }
    }

    private static void ApplyAndRecordPrefabOverride(CameraFollowPlayer2D follow)
    {
        PrefabUtility.RecordPrefabInstancePropertyModifications(follow);
        EditorUtility.SetDirty(follow);
    }

    private static Vector3 GetKeyframePosition(CameraFollowPlayer2D follow, int index)
    {
        var position = follow.GetVerticalBoundaryKeyframePosition(index);
        return new Vector3(position.x, position.y, 0f);
    }

    private static Vector3 GetKeyframePosition(SerializedProperty keyframeProperty)
    {
        return new Vector3(
            keyframeProperty.FindPropertyRelative("playerX").floatValue,
            keyframeProperty.FindPropertyRelative("bottomY").floatValue,
            0f);
    }

    private static void SetKeyframePosition(SerializedProperty keyframeProperty, Vector3 position)
    {
        keyframeProperty.FindPropertyRelative("playerX").floatValue = position.x;
        keyframeProperty.FindPropertyRelative("bottomY").floatValue = position.y;
    }
}
