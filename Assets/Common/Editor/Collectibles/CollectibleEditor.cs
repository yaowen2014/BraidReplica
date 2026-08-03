using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(Collectible))]
[CanEditMultipleObjects]
public sealed class CollectibleEditor : Editor
{
    private const string FragmentCollectionAssetPath = "Assets/Common/Resources/Fragments/FragmentCollection.asset";
    private const string PickupAudioDirectory = "Assets/Audios/Environments/Puzzles";

    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        var fragmentIdProperty = serializedObject.FindProperty("fragmentId");
        var triggerColliderProperty = serializedObject.FindProperty("triggerCollider");
        var bodyProperty = serializedObject.FindProperty("body");
        var audioSourceProperty = serializedObject.FindProperty("audioSource");
        var pickupClipProperty = serializedObject.FindProperty("pickupClip");
        var uncollectedVisualRootProperty = serializedObject.FindProperty("uncollectedVisualRoot");
        var collectedVisualRootProperty = serializedObject.FindProperty("collectedVisualRoot");
        var uncollectedSpriteRendererProperty = serializedObject.FindProperty("uncollectedSpriteRenderer");
        var collectedSpriteRendererProperty = serializedObject.FindProperty("collectedSpriteRenderer");

        DrawScriptField();
        DrawFragmentIdPopup(fragmentIdProperty);

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Pickup Audio", EditorStyles.boldLabel);
        EditorGUILayout.PropertyField(audioSourceProperty);
        DrawPickupClipPopup(pickupClipProperty);

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("References", EditorStyles.boldLabel);
        EditorGUILayout.PropertyField(triggerColliderProperty);
        EditorGUILayout.PropertyField(bodyProperty);
        EditorGUILayout.PropertyField(uncollectedVisualRootProperty);
        EditorGUILayout.PropertyField(collectedVisualRootProperty);
        EditorGUILayout.PropertyField(uncollectedSpriteRendererProperty);
        EditorGUILayout.PropertyField(collectedSpriteRendererProperty);

        serializedObject.ApplyModifiedProperties();
    }

    private void DrawScriptField()
    {
        using (new EditorGUI.DisabledScope(true))
        {
            MonoScript script = null;
            if (target is Collectible collectible)
            {
                script = MonoScript.FromMonoBehaviour(collectible);
            }

            EditorGUILayout.ObjectField("Script", script, typeof(MonoScript), false);
        }
    }

    private static void DrawFragmentIdPopup(SerializedProperty fragmentIdProperty)
    {
        var collection = AssetDatabase.LoadAssetAtPath<FragmentCollection>(FragmentCollectionAssetPath);
        if (collection == null)
        {
            EditorGUILayout.HelpBox(
                $"Missing FragmentCollection asset at '{FragmentCollectionAssetPath}'. Collectible will be disabled at runtime until it is restored.",
                MessageType.Error);
            EditorGUILayout.PropertyField(fragmentIdProperty, new GUIContent("Fragment ID"));
            return;
        }

        var validationErrors = collection.ValidateDefinitions();
        if (validationErrors.Count > 0)
        {
            EditorGUILayout.HelpBox(
                "FragmentCollection has invalid definitions:\n" + string.Join("\n", validationErrors.Take(3)),
                MessageType.Error);
        }

        var definitions = GetSelectableDefinitions(collection);
        if (definitions.Count == 0)
        {
            EditorGUILayout.HelpBox(
                "FragmentCollection contains no selectable definitions. A definition requires a unique FragmentId and both state sprites.",
                MessageType.Error);
            EditorGUILayout.PropertyField(fragmentIdProperty, new GUIContent("Fragment ID"));
            return;
        }

        var currentId = fragmentIdProperty.stringValue?.Trim() ?? string.Empty;
        var options = new List<string> { "<Unassigned>" };
        var values = new List<string> { string.Empty };
        for (var index = 0; index < definitions.Count; index++)
        {
            var definition = definitions[index];
            // Unity treats '/' in popup labels as a submenu separator, so the selector must stay ID-only.
            options.Add(definition.FragmentId);
            values.Add(definition.FragmentId);
        }

        var selectedIndex = values.IndexOf(currentId);
        if (selectedIndex < 0 && !string.IsNullOrWhiteSpace(currentId))
        {
            options.Add($"<Invalid current value: {currentId}>");
            values.Add(currentId);
            selectedIndex = values.Count - 1;
            EditorGUILayout.HelpBox(
                $"Fragment ID '{currentId}' does not resolve to a valid FragmentCollection definition. Choose a valid entry to repair it.",
                MessageType.Error);
        }
        else if (selectedIndex < 0)
        {
            selectedIndex = 0;
        }

        EditorGUI.BeginChangeCheck();
        var nextIndex = EditorGUILayout.Popup("Fragment ID", selectedIndex, options.ToArray());
        if (EditorGUI.EndChangeCheck())
        {
            fragmentIdProperty.stringValue = values[nextIndex];
        }

        if (string.IsNullOrWhiteSpace(currentId))
        {
            EditorGUILayout.HelpBox(
                "Choose a Fragment ID. An unassigned Collectible is hidden and cannot be collected at runtime.",
                MessageType.Warning);
        }
    }

    private static void DrawPickupClipPopup(SerializedProperty pickupClipProperty)
    {
        var clips = AssetDatabase.FindAssets("t:AudioClip", new[] { PickupAudioDirectory })
            .Select(AssetDatabase.GUIDToAssetPath)
            .Where(IsValidPickupClipPath)
            .OrderBy(path => path)
            .Select(AssetDatabase.LoadAssetAtPath<AudioClip>)
            .Where(clip => clip != null)
            .ToList();

        var currentClip = pickupClipProperty.objectReferenceValue as AudioClip;
        if (currentClip != null && !IsValidPickupClipPath(AssetDatabase.GetAssetPath(currentClip)))
        {
            EditorGUILayout.HelpBox(
                $"Pickup Audio must be located under '{PickupAudioDirectory}'. The invalid reference has been cleared.",
                MessageType.Error);
            pickupClipProperty.objectReferenceValue = null;
            currentClip = null;
        }

        var options = new List<string> { "<None>" };
        options.AddRange(clips.Select(clip => AssetDatabase.GetAssetPath(clip).Substring(PickupAudioDirectory.Length + 1)));

        var selectedIndex = currentClip == null ? 0 : clips.IndexOf(currentClip) + 1;
        if (selectedIndex < 0)
        {
            selectedIndex = 0;
        }

        EditorGUI.showMixedValue = pickupClipProperty.hasMultipleDifferentValues;
        EditorGUI.BeginChangeCheck();
        var nextIndex = EditorGUILayout.Popup("Pickup Clip", selectedIndex, options.ToArray());
        if (EditorGUI.EndChangeCheck())
        {
            pickupClipProperty.objectReferenceValue = nextIndex == 0 ? null : clips[nextIndex - 1];
        }

        EditorGUI.showMixedValue = false;
    }

    private static bool IsValidPickupClipPath(string assetPath)
    {
        return !string.IsNullOrWhiteSpace(assetPath) &&
            assetPath.StartsWith(PickupAudioDirectory + "/", System.StringComparison.Ordinal);
    }

    private static List<FragmentDefinition> GetSelectableDefinitions(FragmentCollection collection)
    {
        var uniqueIds = new HashSet<string>();
        return collection.GetOrdered()
            .Where(definition => definition != null &&
                                 !string.IsNullOrWhiteSpace(definition.FragmentId) &&
                                 definition.UncollectedSprite != null &&
                                 definition.CollectedSprite != null &&
                                 uniqueIds.Add(definition.FragmentId))
            .ToList();
    }
}
