using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(CloudBackdropAnimator))]
[CanEditMultipleObjects]
public sealed class CloudBackdropAnimatorEditor : Editor
{
    private const string BandsPropertyName = "bands";
    private const float HandleSizeMultiplier = 0.075f;

    private int activeBandIndex = -1;

    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        if (serializedObject.isEditingMultipleObjects)
        {
            EditorGUILayout.HelpBox("Select one Cloud Backdrop Animator to edit its Band spawn areas in the Scene view.", MessageType.Info);
            return;
        }

        serializedObject.Update();
        var bandsProperty = serializedObject.FindProperty(BandsPropertyName);
        if (bandsProperty == null || bandsProperty.arraySize == 0)
        {
            return;
        }

        activeBandIndex = Mathf.Clamp(activeBandIndex, 0, bandsProperty.arraySize - 1);
        var bandNames = GetBandNames(bandsProperty);

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Scene Spawn Area Editing", EditorStyles.boldLabel);
        activeBandIndex = EditorGUILayout.Popup("Active Band", activeBandIndex, bandNames);
        EditorGUILayout.HelpBox(
            "The Scene view draws every Band's spawn area. Click a colored center marker to select a Band, then drag its center, edges, or corners to move or resize the rectangle.",
            MessageType.Info);
    }

    private void OnSceneGUI()
    {
        if (target is not CloudBackdropAnimator animator || serializedObject.isEditingMultipleObjects)
        {
            return;
        }

        serializedObject.Update();
        var bandsProperty = serializedObject.FindProperty(BandsPropertyName);
        if (bandsProperty == null || bandsProperty.arraySize == 0)
        {
            return;
        }

        activeBandIndex = Mathf.Clamp(activeBandIndex, 0, bandsProperty.arraySize - 1);

        var previousMatrix = Handles.matrix;
        var previousColor = Handles.color;
        try
        {
            Handles.matrix = animator.transform.localToWorldMatrix;
            DrawAllSpawnAreas(bandsProperty, animator);
            DrawActiveSpawnAreaHandles(bandsProperty.GetArrayElementAtIndex(activeBandIndex), animator);
        }
        finally
        {
            Handles.matrix = previousMatrix;
            Handles.color = previousColor;
        }
    }

    private void DrawAllSpawnAreas(SerializedProperty bandsProperty, CloudBackdropAnimator animator)
    {
        for (var index = 0; index < bandsProperty.arraySize; index++)
        {
            var bandProperty = bandsProperty.GetArrayElementAtIndex(index);
            GetNormalizedBounds(bandProperty, out var minimum, out var maximum);

            var color = GetBandColor(index, index == activeBandIndex);
            var corners = GetCorners(minimum, maximum);
            Handles.DrawSolidRectangleWithOutline(corners, new Color(color.r, color.g, color.b, 0.12f), color);

            var center = (minimum + maximum) * 0.5f;
            var centerPosition = new Vector3(center.x, center.y, 0f);
            var worldCenter = animator.transform.TransformPoint(centerPosition);
            var markerSize = HandleUtility.GetHandleSize(worldCenter) * HandleSizeMultiplier;
            Handles.color = color;

            if (index != activeBandIndex && Handles.Button(centerPosition, Quaternion.identity, markerSize, markerSize, Handles.DotHandleCap))
            {
                activeBandIndex = index;
                Repaint();
                SceneView.RepaintAll();
            }

            Handles.Label(new Vector3(minimum.x, maximum.y, 0f), GetBandDisplayName(bandProperty, index));
        }
    }

    private void DrawActiveSpawnAreaHandles(SerializedProperty bandProperty, CloudBackdropAnimator animator)
    {
        GetNormalizedBounds(bandProperty, out var minimum, out var maximum);
        var center = (minimum + maximum) * 0.5f;
        var worldCenter = animator.transform.TransformPoint(new Vector3(center.x, center.y, 0f));
        var handleSize = HandleUtility.GetHandleSize(worldCenter) * HandleSizeMultiplier;

        Handles.color = GetBandColor(activeBandIndex, true);

        EditorGUI.BeginChangeCheck();
        var movedCenter = Handles.FreeMoveHandle(
            new Vector3(center.x, center.y, 0f),
            handleSize,
            Vector3.zero,
            Handles.RectangleHandleCap);
        if (EditorGUI.EndChangeCheck())
        {
            var offset = new Vector2(movedCenter.x - center.x, movedCenter.y - center.y);
            ApplyBounds(bandProperty, minimum + offset, maximum + offset);
            return;
        }

        DrawHorizontalEdgeHandle(bandProperty, minimum, maximum, true, handleSize);
        DrawHorizontalEdgeHandle(bandProperty, minimum, maximum, false, handleSize);
        DrawVerticalEdgeHandle(bandProperty, minimum, maximum, true, handleSize);
        DrawVerticalEdgeHandle(bandProperty, minimum, maximum, false, handleSize);

        DrawCornerHandle(bandProperty, minimum, maximum, true, true, handleSize);
        DrawCornerHandle(bandProperty, minimum, maximum, false, true, handleSize);
        DrawCornerHandle(bandProperty, minimum, maximum, true, false, handleSize);
        DrawCornerHandle(bandProperty, minimum, maximum, false, false, handleSize);
    }

    private void DrawHorizontalEdgeHandle(SerializedProperty bandProperty, Vector2 minimum, Vector2 maximum, bool isMinimum, float handleSize)
    {
        var position = new Vector3(isMinimum ? minimum.x : maximum.x, (minimum.y + maximum.y) * 0.5f, 0f);
        EditorGUI.BeginChangeCheck();
        var movedPosition = Handles.Slider(position, Vector3.right, handleSize, Handles.RectangleHandleCap, 0f);
        if (!EditorGUI.EndChangeCheck())
        {
            return;
        }

        if (isMinimum)
        {
            minimum.x = movedPosition.x;
        }
        else
        {
            maximum.x = movedPosition.x;
        }

        ApplyBounds(bandProperty, minimum, maximum);
    }

    private void DrawVerticalEdgeHandle(SerializedProperty bandProperty, Vector2 minimum, Vector2 maximum, bool isMinimum, float handleSize)
    {
        var position = new Vector3((minimum.x + maximum.x) * 0.5f, isMinimum ? minimum.y : maximum.y, 0f);
        EditorGUI.BeginChangeCheck();
        var movedPosition = Handles.Slider(position, Vector3.up, handleSize, Handles.RectangleHandleCap, 0f);
        if (!EditorGUI.EndChangeCheck())
        {
            return;
        }

        if (isMinimum)
        {
            minimum.y = movedPosition.y;
        }
        else
        {
            maximum.y = movedPosition.y;
        }

        ApplyBounds(bandProperty, minimum, maximum);
    }

    private void DrawCornerHandle(SerializedProperty bandProperty, Vector2 minimum, Vector2 maximum, bool isMinimumX, bool isMinimumY, float handleSize)
    {
        var position = new Vector3(isMinimumX ? minimum.x : maximum.x, isMinimumY ? minimum.y : maximum.y, 0f);
        EditorGUI.BeginChangeCheck();
        var movedPosition = Handles.FreeMoveHandle(position, handleSize, Vector3.zero, Handles.RectangleHandleCap);
        if (!EditorGUI.EndChangeCheck())
        {
            return;
        }

        if (isMinimumX)
        {
            minimum.x = movedPosition.x;
        }
        else
        {
            maximum.x = movedPosition.x;
        }

        if (isMinimumY)
        {
            minimum.y = movedPosition.y;
        }
        else
        {
            maximum.y = movedPosition.y;
        }

        ApplyBounds(bandProperty, minimum, maximum);
    }

    private void ApplyBounds(SerializedProperty bandProperty, Vector2 first, Vector2 second)
    {
        var minimumProperty = bandProperty.FindPropertyRelative("spawnMin");
        var maximumProperty = bandProperty.FindPropertyRelative("spawnMax");
        if (minimumProperty == null || maximumProperty == null)
        {
            return;
        }

        Undo.RecordObject(target, "Edit Cloud Band Spawn Area");
        minimumProperty.vector2Value = Vector2.Min(first, second);
        maximumProperty.vector2Value = Vector2.Max(first, second);
        serializedObject.ApplyModifiedProperties();
        PrefabUtility.RecordPrefabInstancePropertyModifications(target);
        EditorUtility.SetDirty(target);
        SceneView.RepaintAll();
    }

    private static void GetNormalizedBounds(SerializedProperty bandProperty, out Vector2 minimum, out Vector2 maximum)
    {
        var first = bandProperty.FindPropertyRelative("spawnMin").vector2Value;
        var second = bandProperty.FindPropertyRelative("spawnMax").vector2Value;
        minimum = Vector2.Min(first, second);
        maximum = Vector2.Max(first, second);
    }

    private static Vector3[] GetCorners(Vector2 minimum, Vector2 maximum)
    {
        return new[]
        {
            new Vector3(minimum.x, minimum.y, 0f),
            new Vector3(minimum.x, maximum.y, 0f),
            new Vector3(maximum.x, maximum.y, 0f),
            new Vector3(maximum.x, minimum.y, 0f)
        };
    }

    private static Color GetBandColor(int index, bool isActive)
    {
        var hue = Mathf.Repeat((index * 0.61803398875f) + 0.08f, 1f);
        var color = Color.HSVToRGB(hue, isActive ? 0.82f : 0.62f, isActive ? 1f : 0.9f);
        color.a = isActive ? 1f : 0.8f;
        return color;
    }

    private static string[] GetBandNames(SerializedProperty bandsProperty)
    {
        var names = new string[bandsProperty.arraySize];
        for (var index = 0; index < bandsProperty.arraySize; index++)
        {
            names[index] = GetBandDisplayName(bandsProperty.GetArrayElementAtIndex(index), index);
        }

        return names;
    }

    private static string GetBandDisplayName(SerializedProperty bandProperty, int index)
    {
        var bandNameProperty = bandProperty.FindPropertyRelative("bandName");
        var bandName = bandNameProperty == null ? string.Empty : bandNameProperty.stringValue;
        return string.IsNullOrWhiteSpace(bandName) ? $"Band {index + 1}" : $"{index + 1}. {bandName}";
    }
}
