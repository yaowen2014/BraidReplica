using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(CloudBand))]
[CanEditMultipleObjects]
public sealed class CloudBandEditor : Editor
{
    private const float HandleSizeMultiplier = 0.075f;

    private CloudSkin[] availableSkins = Array.Empty<CloudSkin>();
    private string[] availableSkinNames = Array.Empty<string>();

    private void OnEnable()
    {
        RefreshAvailableSkins();
    }

    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        DrawBandProperties();
        serializedObject.ApplyModifiedProperties();
    }

    private void DrawBandProperties()
    {
        EditorGUILayout.PropertyField(serializedObject.FindProperty("bandName"));
        DrawSkinSelector(serializedObject.FindProperty("skin"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("baseRandomSeed"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("deriveSeedFromInstance"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("eventCount"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("piecesPerEvent"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("spawnMin"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("spawnMax"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("lifetimeRange"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("eventScaleRange"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("startScaleMultiplier"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("endScaleMultiplier"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("peakAlphaRange"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("driftDistance"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("wobbleAmplitude"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("pieceSpreadX"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("pieceSpreadY"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("sortingOrder"));

        EditorGUILayout.Space();
        EditorGUILayout.HelpBox(
            "This Cloud Band runs independently. In Play Mode it creates and cleans up its own Runtime Events children.",
            MessageType.Info);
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

        if (GUILayout.Button("Refresh Cloud Skin Choices"))
        {
            RefreshAvailableSkins();
        }
    }

    private void OnSceneGUI()
    {
        if (target is not CloudBand band || targets.Length != 1)
        {
            return;
        }

        var previousMatrix = Handles.matrix;
        var previousColor = Handles.color;
        try
        {
            Handles.matrix = band.transform.localToWorldMatrix;
            GetNormalizedBounds(band, out var minimum, out var maximum);
            var color = Color.HSVToRGB(0.56f, 0.8f, 1f);
            Handles.DrawSolidRectangleWithOutline(GetCorners(minimum, maximum), new Color(color.r, color.g, color.b, 0.12f), color);
            Handles.Label(new Vector3(minimum.x, maximum.y, 0f), string.IsNullOrWhiteSpace(band.bandName) ? band.name : band.bandName);
            DrawSpawnAreaHandles(band, minimum, maximum);
        }
        finally
        {
            Handles.matrix = previousMatrix;
            Handles.color = previousColor;
        }
    }

    private static void DrawSpawnAreaHandles(CloudBand band, Vector2 minimum, Vector2 maximum)
    {
        var center = (minimum + maximum) * 0.5f;
        var worldCenter = band.transform.TransformPoint(new Vector3(center.x, center.y, 0f));
        var handleSize = HandleUtility.GetHandleSize(worldCenter) * HandleSizeMultiplier;

        EditorGUI.BeginChangeCheck();
        var movedCenter = Handles.FreeMoveHandle(new Vector3(center.x, center.y, 0f), handleSize, Vector3.zero, Handles.RectangleHandleCap);
        if (EditorGUI.EndChangeCheck())
        {
            var offset = new Vector2(movedCenter.x - center.x, movedCenter.y - center.y);
            ApplyBounds(band, minimum + offset, maximum + offset);
            return;
        }

        DrawHorizontalEdgeHandle(band, minimum, maximum, true, handleSize);
        DrawHorizontalEdgeHandle(band, minimum, maximum, false, handleSize);
        DrawVerticalEdgeHandle(band, minimum, maximum, true, handleSize);
        DrawVerticalEdgeHandle(band, minimum, maximum, false, handleSize);
        DrawCornerHandle(band, minimum, maximum, true, true, handleSize);
        DrawCornerHandle(band, minimum, maximum, false, true, handleSize);
        DrawCornerHandle(band, minimum, maximum, true, false, handleSize);
        DrawCornerHandle(band, minimum, maximum, false, false, handleSize);
    }

    private static void DrawHorizontalEdgeHandle(CloudBand band, Vector2 minimum, Vector2 maximum, bool isMinimum, float handleSize)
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

        ApplyBounds(band, minimum, maximum);
    }

    private static void DrawVerticalEdgeHandle(CloudBand band, Vector2 minimum, Vector2 maximum, bool isMinimum, float handleSize)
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

        ApplyBounds(band, minimum, maximum);
    }

    private static void DrawCornerHandle(CloudBand band, Vector2 minimum, Vector2 maximum, bool isMinimumX, bool isMinimumY, float handleSize)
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

        ApplyBounds(band, minimum, maximum);
    }

    private static void ApplyBounds(CloudBand band, Vector2 first, Vector2 second)
    {
        Undo.RecordObject(band, "Edit Cloud Band Spawn Area");
        band.spawnMin = Vector2.Min(first, second);
        band.spawnMax = Vector2.Max(first, second);
        PrefabUtility.RecordPrefabInstancePropertyModifications(band);
        EditorUtility.SetDirty(band);
        SceneView.RepaintAll();
    }

    private static void GetNormalizedBounds(CloudBand band, out Vector2 minimum, out Vector2 maximum)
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

    private void RefreshAvailableSkins()
    {
        availableSkins = AssetDatabase.FindAssets("t:CloudSkin")
            .Select(guid => AssetDatabase.LoadAssetAtPath<CloudSkin>(AssetDatabase.GUIDToAssetPath(guid)))
            .Where(skin => skin != null)
            .OrderBy(skin => skin.SkinName, StringComparer.Ordinal)
            .ToArray();
        availableSkinNames = availableSkins.Select(skin => $"{skin.SkinName} ({skin.SpriteCount})").ToArray();
    }
}
