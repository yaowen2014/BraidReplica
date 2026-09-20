using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Read-only Inspector for the global keyframe rewind model. It deliberately
/// talks only to TimeRewindManager.TryInspectGlobalFrame so the UI cannot
/// mutate state pages, lifecycle indexes or live gameplay fields.
/// </summary>
public sealed class TimeRewindDebuggerWindow : EditorWindow
{
    private long inspectedFrameId = -1;
    private long selectedEntityId;
    private int exportRecentFrameCount = TimeRewindFrameExport.DefaultRecentFrameCount;
    private string exportStatus;
    private Vector2 scrollPosition;
    private readonly HashSet<string> expandedPayloads = new();

    [MenuItem("Window/Time Rewind Debugger")]
    private static void Open()
    {
        GetWindow<TimeRewindDebuggerWindow>("Time Rewind Debugger");
    }

    private void OnSelectionChange()
    {
        var entity = Selection.activeGameObject != null
            ? Selection.activeGameObject.GetComponentInParent<RewindEntity>()
            : null;
        if (entity != null && entity.EntityId > 0)
        {
            selectedEntityId = entity.EntityId;
        }

        Repaint();
    }

    private void OnGUI()
    {
        var manager = TimeRewindManager.Instance;
        if (manager == null)
        {
            EditorGUILayout.HelpBox("Enter Play Mode with a TimeRewindManager to inspect global rewind history.", MessageType.Info);
            return;
        }

        DrawTimelineHeader(manager);
        var targetFrame = inspectedFrameId >= 0 ? inspectedFrameId : manager.CurrentTimelineFrameId;
        if (targetFrame < 0)
        {
            EditorGUILayout.HelpBox("No captured rewind frame is available yet.", MessageType.Info);
            return;
        }

        if (!manager.TryInspectGlobalFrame(targetFrame, out var inspection))
        {
            EditorGUILayout.HelpBox($"Frame {targetFrame} has no global keyframe segment.", MessageType.Warning);
            return;
        }

        DrawInspectionHeader(inspection);
        if (inspection.Entities.Count == 0)
        {
            EditorGUILayout.HelpBox("This global frame contains no state-channel entities.", MessageType.Info);
            return;
        }

        var selected = DrawEntityPicker(inspection.Entities);
        if (selected == null)
        {
            return;
        }

        scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition);
        DrawEntityInspection(selected);
        EditorGUILayout.EndScrollView();
    }

    private void DrawTimelineHeader(TimeRewindManager manager)
    {
        EditorGUILayout.LabelField("Timeline", EditorStyles.boldLabel);
        using (new EditorGUILayout.HorizontalScope())
        {
            EditorGUILayout.LabelField("Current", manager.CurrentTimelineFrameId.ToString());
            EditorGUILayout.LabelField("Oldest", manager.OldestTimelineFrameId.ToString());
            EditorGUILayout.LabelField("Keyframe interval", manager.KeyframeIntervalFrames.ToString());
        }

        using (new EditorGUILayout.HorizontalScope())
        {
            var budgetBytes = manager.RewindMemoryBudgetBytes;
            var retainedMiB = manager.RetainedPayloadBytes / (1024f * 1024f);
            var budgetText = budgetBytes <= 0L ? "unlimited" : $"{budgetBytes / (1024f * 1024f):F0} MiB";
            EditorGUILayout.LabelField("Retained payload", $"{retainedMiB:F1} MiB");
            EditorGUILayout.LabelField("Budget", budgetText);
            EditorGUILayout.LabelField("Reclaimed frames", manager.ReclaimedFrameCount.ToString());
        }

        using (new EditorGUILayout.HorizontalScope())
        {
            inspectedFrameId = EditorGUILayout.LongField("Inspect frame", inspectedFrameId >= 0
                ? inspectedFrameId
                : manager.CurrentTimelineFrameId);
            if (GUILayout.Button("Current", GUILayout.Width(70f)))
            {
                inspectedFrameId = manager.CurrentTimelineFrameId;
            }
        }

        using (new EditorGUILayout.HorizontalScope())
        {
            exportRecentFrameCount = Mathf.Max(1, EditorGUILayout.IntField("Export recent frames", exportRecentFrameCount));
            if (GUILayout.Button("Export JSON", GUILayout.Width(100f)))
            {
                var result = TimeRewindFrameExport.ExportRecentFrames(manager, exportRecentFrameCount);
                exportStatus = result.Succeeded
                    ? $"Exported {result.FrameIds.Count} frame(s): {result.FilePath}"
                    : $"Export failed: {result.Error}";
                if (result.Succeeded) Debug.Log(exportStatus);
                else Debug.LogError(exportStatus);
            }
        }
        if (!string.IsNullOrEmpty(exportStatus))
        {
            EditorGUILayout.HelpBox(exportStatus, exportStatus.StartsWith("Export failed:") ? MessageType.Error : MessageType.Info);
        }

        EditorGUILayout.Space(4f);
    }

    private static void DrawInspectionHeader(RewindFrameInspection inspection)
    {
        EditorGUILayout.LabelField("Keyframe segment", EditorStyles.boldLabel);
        using (new EditorGUILayout.HorizontalScope())
        {
            EditorGUILayout.LabelField("Keyframe", inspection.KeyframeFrameId.ToString());
            EditorGUILayout.LabelField("Offset", inspection.SegmentOffset.ToString());
            EditorGUILayout.LabelField("Entities", inspection.Entities.Count.ToString());
        }

        EditorGUILayout.Space(4f);
    }

    private RewindEntityFrameInspection DrawEntityPicker(IReadOnlyList<RewindEntityFrameInspection> entities)
    {
        var labels = new string[entities.Count];
        var selectedIndex = 0;
        for (var i = 0; i < entities.Count; i++)
        {
            var entity = entities[i];
            var name = ResolveStableEntityName(entity);
            labels[i] = $"{entity.EntityId}: {name} ({(entity.IsExist ? "exists" : "absent")})";
            if (entity.EntityId == selectedEntityId)
            {
                selectedIndex = i;
            }
        }

        selectedIndex = EditorGUILayout.Popup("Entity", selectedIndex, labels);
        selectedEntityId = entities[selectedIndex].EntityId;
        return entities[selectedIndex];
    }

    private void DrawEntityInspection(RewindEntityFrameInspection entity)
    {
        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("Entity", EditorStyles.boldLabel);
        EditorGUILayout.LabelField("EntityId", entity.EntityId.ToString());
        EditorGUILayout.LabelField("Target IsExist", entity.IsExist.ToString());
        using (new EditorGUI.DisabledScope(true))
        {
            EditorGUILayout.ObjectField("Runtime instance", entity.GameObjectRef, typeof(RewindEntity), true);
        }

        DrawRecipe(entity.RebuildRecipe);
        DrawExistenceIntervals(entity.ExistenceIntervals);
        DrawLifecycle(entity.LifecycleChanges);
        DrawChannels(entity.EntityId, "Keyframe baseline", entity.BaselineChannels);
        DrawChannels(entity.EntityId, "Target-frame difference", entity.TargetDifferenceChannels);
        DrawChannels(entity.EntityId, "Resolved target state", entity.ResolvedChannels);
    }

    private static void DrawRecipe(RebuildRecipe recipe)
    {
        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("Rebuild recipe", EditorStyles.boldLabel);
        EditorGUILayout.LabelField("Factory key", DisplayEmpty(recipe.FactoryKey));
        EditorGUILayout.LabelField("Asset / scene key", DisplayEmpty(recipe.AssetOrSceneBindingKey));
        EditorGUILayout.LabelField("Generator EntityId", recipe.GeneratorEntityId.ToString());
        EditorGUILayout.LabelField("Parent EntityId", recipe.ParentEntityId.ToString());
        EditorGUILayout.LabelField("Spawn sequence", recipe.SpawnSequence.ToString());
        EditorGUILayout.LabelField("Initialization key", DisplayEmpty(recipe.InitializationKey));
    }

    private static void DrawLifecycle(IReadOnlyList<RewindEntityLifecycleChange> changes)
    {
        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("Lifecycle through inspected frame", EditorStyles.boldLabel);
        if (changes.Count == 0)
        {
            EditorGUILayout.LabelField("Inherited from keyframe baseline");
            return;
        }

        for (var i = 0; i < changes.Count; i++)
        {
            EditorGUILayout.LabelField($"{changes[i].FrameId}: {changes[i].Kind}");
        }
    }

    private static void DrawExistenceIntervals(IReadOnlyList<RewindEntityExistenceInterval> intervals)
    {
        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("Lifecycle existence intervals", EditorStyles.boldLabel);
        if (intervals.Count == 0)
        {
            EditorGUILayout.LabelField("Never exists in this keyframe segment");
            return;
        }

        for (var i = 0; i < intervals.Count; i++)
        {
            var interval = intervals[i];
            var end = interval.EndFrameId == long.MaxValue ? "segment end" : interval.EndFrameId.ToString();
            EditorGUILayout.LabelField($"{interval.StartFrameId} – {end}");
        }
    }

    private void DrawChannels(long entityId, string title, IReadOnlyList<RewindChannelState> channels)
    {
        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField(title, EditorStyles.boldLabel);
        if (channels.Count == 0)
        {
            EditorGUILayout.LabelField("None");
            return;
        }

        for (var i = 0; i < channels.Count; i++)
        {
            var channel = channels[i];
            var payloadKey = $"{entityId}:{title}:{channel.ChannelId}:{channel.Version}";
            using (new EditorGUILayout.HorizontalScope())
            {
                var expanded = expandedPayloads.Contains(payloadKey);
                var nextExpanded = EditorGUILayout.Foldout(expanded, channel.ChannelId, true);
                if (nextExpanded != expanded)
                {
                    if (nextExpanded) expandedPayloads.Add(payloadKey);
                    else expandedPayloads.Remove(payloadKey);
                }

                EditorGUILayout.LabelField($"v{channel.Version}, {channel.Payload.Length} bytes", GUILayout.Width(120f));
                if (GUILayout.Button("Copy Base64", GUILayout.Width(96f)))
                {
                    EditorGUIUtility.systemCopyBuffer = Convert.ToBase64String(channel.Payload ?? Array.Empty<byte>());
                }
            }

            if (expandedPayloads.Contains(payloadKey))
            {
                EditorGUILayout.LabelField("Full payload (hex, read-only)");
                using (new EditorGUI.DisabledScope(true))
                {
                    EditorGUILayout.TextArea(ToHexPayload(channel.Payload), EditorStyles.textArea, GUILayout.MinHeight(64f));
                }
            }
        }
    }

    private static string ToHexPayload(byte[] payload)
    {
        if (payload == null || payload.Length == 0)
        {
            return "<empty>";
        }

        return BitConverter.ToString(payload);
    }

    private static string ResolveStableEntityName(RewindEntityFrameInspection entity)
    {
        if (entity.GameObjectRef != null)
        {
            return entity.GameObjectRef.name;
        }

        var recipe = entity.RebuildRecipe;
        if (!string.IsNullOrWhiteSpace(recipe.AssetOrSceneBindingKey))
        {
            return $"<not materialized: {recipe.AssetOrSceneBindingKey}>";
        }

        return "<destroyed or not materialized>";
    }

    private static string DisplayEmpty(string value) => string.IsNullOrEmpty(value) ? "<none>" : value;
}
