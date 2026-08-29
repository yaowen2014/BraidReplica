using UnityEditor;
using UnityEngine;
using System;
using System.Linq;

[CustomEditor(typeof(CloudBackdropAnimator))]
[CanEditMultipleObjects]
public sealed class CloudBackdropAnimatorEditor : Editor
{
    private const float HandleSizeMultiplier = 0.075f;

    private int activeBandIndex = -1;
    private CloudSkin[] availableSkins = Array.Empty<CloudSkin>();
    private string[] availableSkinNames = Array.Empty<string>();

    private void OnEnable()
    {
        RefreshAvailableSkins();
    }

    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        DrawAnimatorProperties();
        serializedObject.ApplyModifiedProperties();

        if (targets.Length != 1)
        {
            EditorGUILayout.HelpBox("Select one Cloud Backdrop Animator to edit its Band spawn areas in the Scene view.", MessageType.Info);
            return;
        }

        if (target is not CloudBackdropAnimator animator || animator.BandCount == 0)
        {
            return;
        }

        activeBandIndex = GetValidBandIndex(animator, activeBandIndex);
        if (activeBandIndex < 0)
        {
            return;
        }

        var bandNames = GetBandNames(animator);

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Scene Spawn Area Editing", EditorStyles.boldLabel);
        activeBandIndex = EditorGUILayout.Popup("Active Band", activeBandIndex, bandNames);
        EditorGUILayout.HelpBox(
            "The Scene view draws every Band's spawn area. Click a colored center marker to select a Band, then drag its center, edges, or corners to move or resize the rectangle.",
            MessageType.Info);
    }

    private void DrawAnimatorProperties()
    {
        EditorGUILayout.PropertyField(serializedObject.FindProperty("randomSeed"));

        var bandsProperty = serializedObject.FindProperty("bands");
        var desiredBandCount = EditorGUILayout.IntField("Band Count", bandsProperty.arraySize);
        desiredBandCount = Mathf.Max(0, desiredBandCount);
        if (desiredBandCount != bandsProperty.arraySize)
        {
            bandsProperty.arraySize = desiredBandCount;
        }

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Cloud Bands", EditorStyles.boldLabel);
        if (GUILayout.Button("Refresh Cloud Skin Choices"))
        {
            RefreshAvailableSkins();
        }

        for (var index = 0; index < bandsProperty.arraySize; index++)
        {
            DrawBandProperties(bandsProperty.GetArrayElementAtIndex(index), index);
        }
    }

    private void DrawBandProperties(SerializedProperty bandProperty, int index)
    {
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField(GetBandDisplayName(target is CloudBackdropAnimator animator ? animator.GetBand(index) : null, index), EditorStyles.boldLabel);

        EditorGUILayout.PropertyField(bandProperty.FindPropertyRelative("bandName"));
        DrawSkinSelector(bandProperty.FindPropertyRelative("skin"));
        EditorGUILayout.PropertyField(bandProperty.FindPropertyRelative("eventCount"));
        EditorGUILayout.PropertyField(bandProperty.FindPropertyRelative("piecesPerEvent"));
        EditorGUILayout.PropertyField(bandProperty.FindPropertyRelative("spawnMin"));
        EditorGUILayout.PropertyField(bandProperty.FindPropertyRelative("spawnMax"));
        EditorGUILayout.PropertyField(bandProperty.FindPropertyRelative("lifetimeRange"));
        EditorGUILayout.PropertyField(bandProperty.FindPropertyRelative("eventScaleRange"));
        EditorGUILayout.PropertyField(bandProperty.FindPropertyRelative("startScaleMultiplier"));
        EditorGUILayout.PropertyField(bandProperty.FindPropertyRelative("endScaleMultiplier"));
        EditorGUILayout.PropertyField(bandProperty.FindPropertyRelative("peakAlphaRange"));
        EditorGUILayout.PropertyField(bandProperty.FindPropertyRelative("driftDistance"));
        EditorGUILayout.PropertyField(bandProperty.FindPropertyRelative("wobbleAmplitude"));
        EditorGUILayout.PropertyField(bandProperty.FindPropertyRelative("pieceSpreadX"));
        EditorGUILayout.PropertyField(bandProperty.FindPropertyRelative("pieceSpreadY"));
        EditorGUILayout.PropertyField(bandProperty.FindPropertyRelative("sortingOrder"));
        EditorGUILayout.EndVertical();
    }

    private void DrawSkinSelector(SerializedProperty skinProperty)
    {
        if (availableSkins.Length == 0)
        {
            EditorGUILayout.HelpBox("No Cloud Skin assets were found. Use Tools/Braid Replica/Background/Rebuild Cloud Skins to create them.", MessageType.Error);
            return;
        }

        var currentSkin = skinProperty.objectReferenceValue as CloudSkin;
        var currentIndex = Array.IndexOf(availableSkins, currentSkin);
        if (currentIndex < 0)
        {
            currentIndex = Array.FindIndex(availableSkins, skin => skin.SkinName == "Skin02");
            currentIndex = currentIndex < 0 ? 0 : currentIndex;
            skinProperty.objectReferenceValue = availableSkins[currentIndex];
        }

        var selectedIndex = EditorGUILayout.Popup("Cloud Skin", currentIndex, availableSkinNames);
        if (selectedIndex != currentIndex)
        {
            skinProperty.objectReferenceValue = availableSkins[selectedIndex];
        }

        var selectedSkin = skinProperty.objectReferenceValue as CloudSkin;
        if (selectedSkin == null)
        {
            return;
        }

        EditorGUILayout.LabelField("Skin Contents", $"{selectedSkin.SpriteCount} sprites · Cloud_Row{selectedSkin.SkinName.Substring("Skin".Length)}_*");
        if (selectedSkin.SpriteCount > 0)
        {
            EditorGUILayout.ObjectField("Preview Sprite", selectedSkin.Sprites[0], typeof(Sprite), false);
        }
    }

    private void RefreshAvailableSkins()
    {
        availableSkins = AssetDatabase.FindAssets("t:CloudSkin")
            .Select(guid => AssetDatabase.LoadAssetAtPath<CloudSkin>(AssetDatabase.GUIDToAssetPath(guid)))
            .Where(skin => skin != null)
            .OrderBy(skin => skin.SkinName, StringComparer.Ordinal)
            .ToArray();
        availableSkinNames = availableSkins.Select(skin => $"{skin.SkinName} ({skin.SpriteCount})").ToArray();
    }

    private void OnSceneGUI()
    {
        if (target is not CloudBackdropAnimator animator || targets.Length != 1)
        {
            return;
        }

        if (animator.BandCount == 0)
        {
            return;
        }

        activeBandIndex = GetValidBandIndex(animator, activeBandIndex);
        if (activeBandIndex < 0)
        {
            return;
        }

        var previousMatrix = Handles.matrix;
        var previousColor = Handles.color;
        try
        {
            Handles.matrix = animator.transform.localToWorldMatrix;
            DrawAllSpawnAreas(animator);
            DrawActiveSpawnAreaHandles(animator, animator.GetBand(activeBandIndex));
        }
        finally
        {
            Handles.matrix = previousMatrix;
            Handles.color = previousColor;
        }
    }

    private void DrawAllSpawnAreas(CloudBackdropAnimator animator)
    {
        for (var index = 0; index < animator.BandCount; index++)
        {
            var band = animator.GetBand(index);
            if (band == null)
            {
                continue;
            }

            GetNormalizedBounds(band, out var minimum, out var maximum);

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

            Handles.Label(new Vector3(minimum.x, maximum.y, 0f), GetBandDisplayName(band, index));
        }
    }

    private void DrawActiveSpawnAreaHandles(CloudBackdropAnimator animator, CloudBackdropAnimator.CloudBand band)
    {
        if (band == null)
        {
            return;
        }

        GetNormalizedBounds(band, out var minimum, out var maximum);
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
            ApplyBounds(animator, band, minimum + offset, maximum + offset);
            return;
        }

        DrawHorizontalEdgeHandle(animator, band, minimum, maximum, true, handleSize);
        DrawHorizontalEdgeHandle(animator, band, minimum, maximum, false, handleSize);
        DrawVerticalEdgeHandle(animator, band, minimum, maximum, true, handleSize);
        DrawVerticalEdgeHandle(animator, band, minimum, maximum, false, handleSize);

        DrawCornerHandle(animator, band, minimum, maximum, true, true, handleSize);
        DrawCornerHandle(animator, band, minimum, maximum, false, true, handleSize);
        DrawCornerHandle(animator, band, minimum, maximum, true, false, handleSize);
        DrawCornerHandle(animator, band, minimum, maximum, false, false, handleSize);
    }

    private void DrawHorizontalEdgeHandle(CloudBackdropAnimator animator, CloudBackdropAnimator.CloudBand band, Vector2 minimum, Vector2 maximum, bool isMinimum, float handleSize)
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

        ApplyBounds(animator, band, minimum, maximum);
    }

    private void DrawVerticalEdgeHandle(CloudBackdropAnimator animator, CloudBackdropAnimator.CloudBand band, Vector2 minimum, Vector2 maximum, bool isMinimum, float handleSize)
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

        ApplyBounds(animator, band, minimum, maximum);
    }

    private void DrawCornerHandle(CloudBackdropAnimator animator, CloudBackdropAnimator.CloudBand band, Vector2 minimum, Vector2 maximum, bool isMinimumX, bool isMinimumY, float handleSize)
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

        ApplyBounds(animator, band, minimum, maximum);
    }

    private static void ApplyBounds(CloudBackdropAnimator animator, CloudBackdropAnimator.CloudBand band, Vector2 first, Vector2 second)
    {
        Undo.RecordObject(animator, "Edit Cloud Band Spawn Area");
        band.spawnMin = Vector2.Min(first, second);
        band.spawnMax = Vector2.Max(first, second);
        PrefabUtility.RecordPrefabInstancePropertyModifications(animator);
        EditorUtility.SetDirty(animator);
        SceneView.RepaintAll();
    }

    private static void GetNormalizedBounds(CloudBackdropAnimator.CloudBand band, out Vector2 minimum, out Vector2 maximum)
    {
        minimum = Vector2.Min(band.spawnMin, band.spawnMax);
        maximum = Vector2.Max(band.spawnMin, band.spawnMax);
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

    private static int GetValidBandIndex(CloudBackdropAnimator animator, int preferredIndex)
    {
        if (animator.GetBand(preferredIndex) != null)
        {
            return preferredIndex;
        }

        for (var index = 0; index < animator.BandCount; index++)
        {
            if (animator.GetBand(index) != null)
            {
                return index;
            }
        }

        return -1;
    }

    private static string[] GetBandNames(CloudBackdropAnimator animator)
    {
        var names = new string[animator.BandCount];
        for (var index = 0; index < animator.BandCount; index++)
        {
            names[index] = GetBandDisplayName(animator.GetBand(index), index);
        }

        return names;
    }

    private static string GetBandDisplayName(CloudBackdropAnimator.CloudBand band, int index)
    {
        var bandName = band == null ? string.Empty : band.bandName;
        return string.IsNullOrWhiteSpace(bandName) ? $"Band {index + 1}" : $"{index + 1}. {bandName}";
    }
}
