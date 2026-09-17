using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Writes detached, read-only global-timeline inspections to JSON diagnostics files.</summary>
public static class TimeRewindFrameExport
{
    public const int DefaultRecentFrameCount = 120;

    public readonly struct ExportResult
    {
        public ExportResult(bool succeeded, string filePath, int requestedFrameCount, IReadOnlyList<long> frameIds, string error)
        {
            Succeeded = succeeded;
            FilePath = filePath ?? string.Empty;
            RequestedFrameCount = requestedFrameCount;
            FrameIds = frameIds ?? Array.Empty<long>();
            Error = error ?? string.Empty;
        }

        public bool Succeeded { get; }
        public string FilePath { get; }
        public int RequestedFrameCount { get; }
        public IReadOnlyList<long> FrameIds { get; }
        public string Error { get; }
    }

    public static ExportResult ExportRecentFrames(TimeRewindManager manager, int requestedFrameCount = DefaultRecentFrameCount)
    {
        if (manager == null)
        {
            return Failed(requestedFrameCount, "TimeRewindManager is not available.");
        }

        var retainedFrameIds = new List<long>();
        manager.CopyRetainedTimelineFrameIds(retainedFrameIds);
        var count = Mathf.Clamp(requestedFrameCount, 0, retainedFrameIds.Count);
        if (count < retainedFrameIds.Count)
        {
            retainedFrameIds.RemoveRange(0, retainedFrameIds.Count - count);
        }

        return ExportFrames(manager, retainedFrameIds, requestedFrameCount);
    }

    public static ExportResult ExportAllRetainedFrames(TimeRewindManager manager)
    {
        if (manager == null)
        {
            return Failed(0, "TimeRewindManager is not available.");
        }

        var retainedFrameIds = new List<long>();
        manager.CopyRetainedTimelineFrameIds(retainedFrameIds);
        return ExportFrames(manager, retainedFrameIds, retainedFrameIds.Count);
    }

    private static ExportResult ExportFrames(TimeRewindManager manager, List<long> frameIds, int requestedFrameCount)
    {
        try
        {
            var document = new ExportDocument
            {
                scene = SceneManager.GetActiveScene().name,
                exportedAtUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                requestedFrameCount = requestedFrameCount,
                exportedFrameCount = frameIds.Count,
                firstFrameId = frameIds.Count > 0 ? frameIds[0] : -1,
                lastFrameId = frameIds.Count > 0 ? frameIds[frameIds.Count - 1] : -1
            };

            for (var i = 0; i < frameIds.Count; i++)
            {
                if (!manager.TryInspectGlobalFrame(frameIds[i], out var inspection))
                {
                    return Failed(requestedFrameCount, $"Retained frame {frameIds[i]} could not be inspected.");
                }

                document.frames.Add(BuildFrame(inspection));
            }

            var directory = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Library", "TimeRewindDiagnostics"));
            Directory.CreateDirectory(directory);
            var fileName = $"KC062_{DateTime.UtcNow:yyyyMMdd_HHmmss_fff}_frames_{document.firstFrameId}_{document.lastFrameId}.json";
            var filePath = Path.Combine(directory, fileName);
            File.WriteAllText(filePath, JsonUtility.ToJson(document, true));
            return new ExportResult(true, filePath, requestedFrameCount, frameIds.ToArray(), string.Empty);
        }
        catch (Exception exception)
        {
            return Failed(requestedFrameCount, exception.ToString());
        }
    }

    private static ExportResult Failed(int requestedFrameCount, string error) =>
        new(false, string.Empty, requestedFrameCount, Array.Empty<long>(), error);

    private static FrameRecord BuildFrame(RewindFrameInspection inspection)
    {
        var result = new FrameRecord
        {
            frameId = inspection.FrameId,
            keyframeFrameId = inspection.KeyframeFrameId,
            segmentOffset = inspection.SegmentOffset
        };
        for (var i = 0; i < inspection.Entities.Count; i++) result.entities.Add(BuildEntity(inspection.Entities[i]));
        return result;
    }

    private static EntityRecord BuildEntity(RewindEntityFrameInspection inspection)
    {
        var recipe = inspection.RebuildRecipe;
        var result = new EntityRecord
        {
            entityId = inspection.EntityId,
            isExist = inspection.IsExist,
            rebuildRecipe = new RebuildRecipeRecord
            {
                factoryKey = recipe.FactoryKey,
                assetOrSceneBindingKey = recipe.AssetOrSceneBindingKey,
                generatorEntityId = recipe.GeneratorEntityId,
                parentEntityId = recipe.ParentEntityId,
                spawnSequence = recipe.SpawnSequence,
                initializationKey = recipe.InitializationKey
            }
        };
        for (var i = 0; i < inspection.ExistenceIntervals.Count; i++)
        {
            var interval = inspection.ExistenceIntervals[i];
            result.existenceIntervals.Add(new ExistenceIntervalRecord { startFrameId = interval.StartFrameId, endFrameId = interval.EndFrameId });
        }
        for (var i = 0; i < inspection.LifecycleChanges.Count; i++)
        {
            var change = inspection.LifecycleChanges[i];
            result.lifecycleChanges.Add(new LifecycleRecord { frameId = change.FrameId, entityId = change.EntityId, kind = change.Kind.ToString() });
        }
        AddChannels(result.baselineChannels, inspection.BaselineChannels);
        AddChannels(result.targetDifferenceChannels, inspection.TargetDifferenceChannels);
        AddChannels(result.resolvedChannels, inspection.ResolvedChannels);
        return result;
    }

    private static void AddChannels(List<ChannelRecord> destination, IReadOnlyList<RewindChannelState> channels)
    {
        for (var i = 0; i < channels.Count; i++) destination.Add(BuildChannel(channels[i]));
    }

    private static ChannelRecord BuildChannel(RewindChannelState channel)
    {
        var payload = channel.Payload ?? Array.Empty<byte>();
        var result = new ChannelRecord
        {
            channelId = channel.ChannelId,
            version = channel.Version,
            payloadByteCount = payload.Length,
            payloadBase64 = Convert.ToBase64String(payload)
        };
        try
        {
            result.summary = BuildSummary(channel.ChannelId, payload);
        }
        catch (Exception exception)
        {
            result.decodeError = exception.Message;
        }
        return result;
    }

    private static string BuildSummary(string channelId, byte[] payload)
    {
        var reader = new RewindStateReader(new ArraySegment<byte>(payload));
        if (channelId == "unity.transform/v1")
        {
            return $"localPosition={Format(reader.ReadVector3())}; localRotation={Format(reader.ReadQuaternion())}; localScale={Format(reader.ReadVector3())}";
        }
        if (channelId == "unity.rigidbody2d/v1")
        {
            var position = reader.ReadVector2();
            var rotation = reader.ReadSingle();
            var velocity = reader.ReadVector2();
            var angularVelocity = reader.ReadSingle();
            var gravityScale = reader.ReadSingle();
            var constraints = (RigidbodyConstraints2D)reader.ReadInt32();
            return $"position={Format(position)}; rotation={Format(rotation)}; linearVelocity={Format(velocity)}; angularVelocity={Format(angularVelocity)}; gravityScale={Format(gravityScale)}; constraints={constraints}";
        }
        return string.Empty;
    }

    private static string Format(Vector2 value) => $"({Format(value.x)}, {Format(value.y)})";
    private static string Format(Vector3 value) => $"({Format(value.x)}, {Format(value.y)}, {Format(value.z)})";
    private static string Format(Quaternion value) => $"({Format(value.x)}, {Format(value.y)}, {Format(value.z)}, {Format(value.w)})";
    private static string Format(float value) => value.ToString("0.#####", CultureInfo.InvariantCulture);

    [Serializable] private sealed class ExportDocument
    {
        public int schemaVersion = 1;
        public string scene;
        public string exportedAtUtc;
        public int requestedFrameCount;
        public int exportedFrameCount;
        public long firstFrameId;
        public long lastFrameId;
        public List<FrameRecord> frames = new();
    }

    [Serializable] private sealed class FrameRecord
    {
        public long frameId;
        public long keyframeFrameId;
        public long segmentOffset;
        public List<EntityRecord> entities = new();
    }

    [Serializable] private sealed class EntityRecord
    {
        public long entityId;
        public bool isExist;
        public RebuildRecipeRecord rebuildRecipe;
        public List<ExistenceIntervalRecord> existenceIntervals = new();
        public List<LifecycleRecord> lifecycleChanges = new();
        public List<ChannelRecord> baselineChannels = new();
        public List<ChannelRecord> targetDifferenceChannels = new();
        public List<ChannelRecord> resolvedChannels = new();
    }

    [Serializable] private sealed class RebuildRecipeRecord
    {
        public string factoryKey;
        public string assetOrSceneBindingKey;
        public long generatorEntityId;
        public long parentEntityId;
        public int spawnSequence;
        public string initializationKey;
    }

    [Serializable] private sealed class ExistenceIntervalRecord { public long startFrameId; public long endFrameId; }
    [Serializable] private sealed class LifecycleRecord { public long frameId; public long entityId; public string kind; }
    [Serializable] private sealed class ChannelRecord
    {
        public string channelId;
        public int version;
        public int payloadByteCount;
        public string payloadBase64;
        public string summary;
        public string decodeError;
    }
}
