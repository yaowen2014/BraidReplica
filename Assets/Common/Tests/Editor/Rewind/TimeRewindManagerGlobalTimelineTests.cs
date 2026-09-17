using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

[TestFixture]
public sealed class TimeRewindManagerGlobalTimelineTests
{
    [Test]
    public void GlobalCaptureStartsNewKeyframeSegmentsAtTheConfiguredFrameInterval()
    {
        var managerObject = new GameObject("Global Timeline Manager Test");
        var entityObject = new GameObject("Global Timeline Entity Test");
        try
        {
            var manager = managerObject.AddComponent<TimeRewindManager>();
            var entity = entityObject.AddComponent<RewindEntity>();
            entityObject.AddComponent<RewindTransformStateChannel>();
            manager.RegisterEntity(entity);
            SetPrivateField(manager, "keyframeIntervalFrames", 2);

            entityObject.transform.localPosition = new Vector3(10f, 0f, 0f);
            CaptureGlobalFrame(manager, 10);
            entityObject.transform.localPosition = new Vector3(11f, 0f, 0f);
            CaptureGlobalFrame(manager, 11);
            entityObject.transform.localPosition = new Vector3(12f, 0f, 0f);
            CaptureGlobalFrame(manager, 12);

            var timeline = manager.HistoryStore.GlobalTimeline;
            Assert.That(timeline.SegmentCount, Is.EqualTo(2));
            Assert.That(timeline.NewestKeyframeFrameId, Is.EqualTo(12));
            Assert.That(timeline.TryResolveFrame(11, out var beforeSecondKeyframe), Is.True);
            Assert.That(beforeSecondKeyframe.KeyframeFrameId, Is.EqualTo(10));
            Assert.That(ReadLocalPositionX(beforeSecondKeyframe.Entities[0]), Is.EqualTo(11f));
            Assert.That(timeline.TryResolveFrame(12, out var secondKeyframe), Is.True);
            Assert.That(secondKeyframe.KeyframeFrameId, Is.EqualTo(12));
            Assert.That(ReadLocalPositionX(secondKeyframe.Entities[0]), Is.EqualTo(12f));
        }
        finally
        {
            Object.DestroyImmediate(entityObject);
            Object.DestroyImmediate(managerObject);
        }
    }

    [Test]
    public void GlobalCaptureExcludesEntitiesMarkedToIgnoreTimeRewind()
    {
        var managerObject = new GameObject("Ignored Global Timeline Manager Test");
        var ignoredObject = new GameObject("Ignored Global Timeline Entity Test");
        try
        {
            var manager = managerObject.AddComponent<TimeRewindManager>();
            var entity = ignoredObject.AddComponent<RewindEntity>();
            ignoredObject.AddComponent<IgnoreTimeRewind>();
            ignoredObject.AddComponent<RewindTransformStateChannel>();
            manager.RegisterEntity(entity);

            CaptureGlobalFrame(manager, 10);

            Assert.That(manager.HistoryStore.GlobalTimeline.SegmentCount, Is.EqualTo(0));
        }
        finally
        {
            Object.DestroyImmediate(ignoredObject);
            Object.DestroyImmediate(managerObject);
        }
    }

    [Test]
    public void GlobalDifferenceCaptureDoesNotCreateIgnoredEntities()
    {
        var managerObject = new GameObject("Ignored Difference Manager Test");
        var trackedObject = new GameObject("Tracked Difference Entity Test");
        var ignoredObject = new GameObject("Ignored Difference Entity Test");
        try
        {
            var manager = managerObject.AddComponent<TimeRewindManager>();
            var trackedEntity = trackedObject.AddComponent<RewindEntity>();
            trackedObject.AddComponent<RewindTransformStateChannel>();
            manager.RegisterEntity(trackedEntity);
            CaptureGlobalFrame(manager, 10);

            var ignoredEntity = ignoredObject.AddComponent<RewindEntity>();
            ignoredObject.AddComponent<IgnoreTimeRewind>();
            ignoredObject.AddComponent<RewindTransformStateChannel>();
            manager.RegisterEntity(ignoredEntity);
            CaptureGlobalFrame(manager, 11);

            Assert.That(manager.HistoryStore.GlobalTimeline.TryResolveFrame(11, out var resolvedFrame), Is.True);
            Assert.That(resolvedFrame.Entities.Any(entity => entity.EntityId == ignoredEntity.EntityId), Is.False);
            Assert.That(resolvedFrame.Entities.Any(entity => entity.EntityId == trackedEntity.EntityId), Is.True);
        }
        finally
        {
            Object.DestroyImmediate(ignoredObject);
            Object.DestroyImmediate(trackedObject);
            Object.DestroyImmediate(managerObject);
        }
    }

    [Test]
    public void ManagerRestoreUsesTheTargetGlobalFrameAndRunsDerivedSyncAfterChannels()
    {
        var managerObject = new GameObject("Global Direct Restore Manager Test");
        var entityObject = new GameObject("Global Direct Restore Entity Test");
        try
        {
            var manager = managerObject.AddComponent<TimeRewindManager>();
            var entity = entityObject.AddComponent<RewindEntity>();
            entityObject.AddComponent<RewindTransformStateChannel>();
            var probe = entityObject.AddComponent<DirectRestoreProbe>();
            manager.RegisterEntity(entity);

            entityObject.transform.localPosition = new Vector3(10f, 0f, 0f);
            probe.Value = 10;
            CaptureGlobalFrame(manager, 10);

            entityObject.transform.localPosition = new Vector3(11f, 0f, 0f);
            probe.Value = 11;
            CaptureGlobalFrame(manager, 11);

            entityObject.transform.localPosition = new Vector3(99f, 0f, 0f);
            probe.Value = 99;
            RestoreGlobalFrame(manager, 11);

            Assert.That(entityObject.transform.localPosition.x, Is.EqualTo(11f));
            Assert.That(probe.Value, Is.EqualTo(11));
            Assert.That(probe.DerivedValue, Is.EqualTo(22));
        }
        finally
        {
            Object.DestroyImmediate(entityObject);
            Object.DestroyImmediate(managerObject);
        }
    }

    [Test]
    public void ManagerInspectionRejectsFramesDiscardedByANewTimelineBranch()
    {
        var managerObject = new GameObject("Global Branch Inspection Manager Test");
        var entityObject = new GameObject("Global Branch Inspection Entity Test");
        try
        {
            var manager = managerObject.AddComponent<TimeRewindManager>();
            var entity = entityObject.AddComponent<RewindEntity>();
            entityObject.AddComponent<RewindTransformStateChannel>();
            manager.RegisterEntity(entity);

            entityObject.transform.localPosition = new Vector3(10f, 0f, 0f);
            CaptureTimelineFixedFrame(manager);
            var originalFrameId = manager.CurrentTimelineFrameId;
            entityObject.transform.localPosition = new Vector3(11f, 0f, 0f);
            CaptureTimelineFixedFrame(manager);
            var discardedFrameId = manager.CurrentTimelineFrameId;

            Assert.That(manager.TryRestoreGlobalFrame(originalFrameId), Is.True);
            manager.SetRewinding(false);
            entityObject.transform.localPosition = new Vector3(12f, 0f, 0f);
            CaptureTimelineFixedFrame(manager);

            Assert.That(manager.TryInspectGlobalFrame(originalFrameId, out _), Is.True);
            Assert.That(manager.TryInspectGlobalFrame(discardedFrameId, out _), Is.False);
        }
        finally
        {
            Object.DestroyImmediate(entityObject);
            Object.DestroyImmediate(managerObject);
        }
    }

    [Test]
    public void RetainedFrameIdCopyUsesActualBranchFrameIdsAndDoesNotExposeTimelineStorage()
    {
        var managerObject = new GameObject("Retained Frame ID Copy Manager Test");
        var entityObject = new GameObject("Retained Frame ID Copy Entity Test");
        try
        {
            var manager = managerObject.AddComponent<TimeRewindManager>();
            var entity = entityObject.AddComponent<RewindEntity>();
            entityObject.AddComponent<RewindTransformStateChannel>();
            manager.RegisterEntity(entity);

            CaptureTimelineFixedFrame(manager);
            var firstFrameId = manager.CurrentTimelineFrameId;
            CaptureTimelineFixedFrame(manager);
            var discardedFrameId = manager.CurrentTimelineFrameId;
            Assert.That(manager.TryRestoreGlobalFrame(firstFrameId), Is.True);
            manager.SetRewinding(false);
            CaptureTimelineFixedFrame(manager);
            var branchFrameId = manager.CurrentTimelineFrameId;

            var copiedFrameIds = new List<long>();
            manager.CopyRetainedTimelineFrameIds(copiedFrameIds);
            Assert.That(copiedFrameIds, Is.EqualTo(new[] { firstFrameId, branchFrameId }));
            Assert.That(copiedFrameIds.Contains(discardedFrameId), Is.False);

            copiedFrameIds.Clear();
            manager.CopyRetainedTimelineFrameIds(copiedFrameIds);
            Assert.That(copiedFrameIds, Is.EqualTo(new[] { firstFrameId, branchFrameId }));

            var export = TimeRewindFrameExport.ExportAllRetainedFrames(manager);
            Assert.That(export.Succeeded, Is.True, export.Error);
            Assert.That(export.FrameIds, Is.EqualTo(new[] { firstFrameId, branchFrameId }));
            Assert.That(export.FrameIds.Contains(discardedFrameId), Is.False);
        }
        finally
        {
            Object.DestroyImmediate(entityObject);
            Object.DestroyImmediate(managerObject);
        }
    }

    [Test]
    public void FrameExportWritesResolvedPayloadWithoutChangingTimelineOrEntityState()
    {
        var managerObject = new GameObject("Frame Export Manager Test");
        var entityObject = new GameObject("Frame Export Entity Test");
        try
        {
            var manager = managerObject.AddComponent<TimeRewindManager>();
            var entity = entityObject.AddComponent<RewindEntity>();
            entityObject.AddComponent<RewindTransformStateChannel>();
            manager.RegisterEntity(entity);
            for (var i = 0; i < 3; i++)
            {
                entityObject.transform.localPosition = new Vector3(10f + i, 0f, 0f);
                CaptureTimelineFixedFrame(manager);
            }

            var currentFrameId = manager.CurrentTimelineFrameId;
            var capturedFrameCount = manager.HistoryStore.CurrentStatistics.CapturedFrameCount;
            var positionBeforeExport = entityObject.transform.localPosition;
            var result = TimeRewindFrameExport.ExportRecentFrames(manager, 2);

            Assert.That(result.Succeeded, Is.True, result.Error);
            Assert.That(result.FrameIds, Is.EqualTo(new[] { currentFrameId - 1, currentFrameId }));
            Assert.That(File.Exists(result.FilePath), Is.True);
            var json = File.ReadAllText(result.FilePath);
            Assert.That(manager.TryInspectGlobalFrame(currentFrameId, out var currentInspection), Is.True);
            var transformChannel = currentInspection.Entities.Single(candidate => candidate.EntityId == entity.EntityId)
                .ResolvedChannels.Single(channel => channel.ChannelId == "unity.transform/v1");
            Assert.That(json, Does.Contain("\"exportedFrameCount\": 2"));
            Assert.That(json, Does.Contain("\"channelId\": \"unity.transform/v1\""));
            Assert.That(json, Does.Contain("\"summary\": \"localPosition=(12"));
            Assert.That(json, Does.Contain(System.Convert.ToBase64String(transformChannel.Payload)));
            Assert.That(manager.CurrentTimelineFrameId, Is.EqualTo(currentFrameId));
            Assert.That(manager.HistoryStore.CurrentStatistics.CapturedFrameCount, Is.EqualTo(capturedFrameCount));
            Assert.That(entityObject.transform.localPosition, Is.EqualTo(positionBeforeExport));
        }
        finally
        {
            Object.DestroyImmediate(entityObject);
            Object.DestroyImmediate(managerObject);
        }
    }

    [Test]
    public void ProjectileCannonVerticalSliceUsesOnlyCentralizedContracts()
    {
        Assert.That(typeof(IRewindEntityStateChannel).IsAssignableFrom(typeof(ProjectileCannonSpawner)), Is.True);
        Assert.That(typeof(IRewindEntityStateChannel).IsAssignableFrom(typeof(CannonProjectile)), Is.True);
    }

    [Test]
    public void CannonSpawnerUsesTheCentralizedGeneratorContract()
    {
        Assert.That(typeof(IRewindEntityStateChannel).IsAssignableFrom(typeof(CannonSpawner)), Is.True);
        Assert.That(typeof(IRewindEntityFactory).IsAssignableFrom(typeof(CannonSpawner)), Is.True);
        Assert.That(typeof(IRewindPostRestore).IsAssignableFrom(typeof(CannonSpawner)), Is.True);
    }

    [Test]
    public void EnemyPatrolUsesCentralizedStateAndBoundaryContracts()
    {
        Assert.That(typeof(IRewindEntityStateChannel).IsAssignableFrom(typeof(EnemyPatrol)), Is.True);
        Assert.That(typeof(IRewindPostRestore).IsAssignableFrom(typeof(EnemyPatrol)), Is.True);
        Assert.That(typeof(IRewindTimeControlListener).IsAssignableFrom(typeof(EnemyPatrol)), Is.True);
    }

    [Test]
    public void EnemyPatrolTimeControlPauseKeepsRestoredAirborneVelocity()
    {
        var enemyObject = new GameObject("Airborne Cannon Enemy Rewind Test");
        try
        {
            var body = enemyObject.AddComponent<Rigidbody2D>();
            enemyObject.AddComponent<BoxCollider2D>();
            enemyObject.AddComponent<EnemyPatrol>();
            body.linearVelocity = new Vector2(5f, -1.5f);
            body.angularVelocity = 30f;

            InvokePrivateMethod(enemyObject.GetComponent<EnemyPatrol>(), "ApplyTimeControlPauseState");

            Assert.That(body.linearVelocity, Is.EqualTo(new Vector2(5f, -1.5f)));
            Assert.That(body.angularVelocity, Is.EqualTo(30f).Within(0.001f));
        }
        finally
        {
            Object.DestroyImmediate(enemyObject);
        }
    }

    [Test]
    public void EnvironmentAndDoorParticipantsUseCentralizedStateContracts()
    {
        var timeControlledTypes = new[]
        {
            typeof(SolidMovingPlatform),
            typeof(CloudPlatform)
        };

        for (var i = 0; i < timeControlledTypes.Length; i++)
        {
            Assert.That(typeof(IRewindEntityStateChannel).IsAssignableFrom(timeControlledTypes[i]), Is.True);
            Assert.That(typeof(IRewindPostRestore).IsAssignableFrom(timeControlledTypes[i]), Is.True);
            Assert.That(typeof(IRewindTimeControlListener).IsAssignableFrom(timeControlledTypes[i]), Is.True);
        }

        Assert.That(typeof(IRewindEntityStateChannel).IsAssignableFrom(typeof(EnemyClearUnlockDoor)), Is.True);
        Assert.That(typeof(IRewindPostRestore).IsAssignableFrom(typeof(EnemyClearUnlockDoor)), Is.True);
    }

    [Test]
    public void CloudPlatformCannonUsesTheCentralizedFactoryAndBoundaryContracts()
    {
        Assert.That(typeof(IRewindEntityStateChannel).IsAssignableFrom(typeof(CloudPlatformCannonSpawner)), Is.True);
        Assert.That(typeof(IRewindEntityFactory).IsAssignableFrom(typeof(CloudPlatformCannonSpawner)), Is.True);
        Assert.That(typeof(IRewindPostRestore).IsAssignableFrom(typeof(CloudPlatformCannonSpawner)), Is.True);
        Assert.That(typeof(IRewindTimeControlListener).IsAssignableFrom(typeof(CloudPlatformCannonSpawner)), Is.True);
    }

    [Test]
    public void PresentationParticipantsUseCentralizedStateContracts()
    {
        Assert.That(typeof(IRewindEntityStateChannel).IsAssignableFrom(typeof(ParallaxLayer)), Is.True);

        Assert.That(typeof(IRewindEntityStateChannel).IsAssignableFrom(typeof(BackgroundMusicRewindPlayer)), Is.True);
        Assert.That(typeof(IRewindPostRestore).IsAssignableFrom(typeof(BackgroundMusicRewindPlayer)), Is.True);
        Assert.That(typeof(IRewindTimeControlListener).IsAssignableFrom(typeof(BackgroundMusicRewindPlayer)), Is.True);
    }

    [Test]
    public void CloudPlatformVisualUsesCentralizedVariableLengthState()
    {
        Assert.That(typeof(IRewindEntityStateChannel).IsAssignableFrom(typeof(CloudPlatformV2Visual)), Is.True);
        Assert.That(typeof(IRewindPostRestore).IsAssignableFrom(typeof(CloudPlatformV2Visual)), Is.True);
        Assert.That(typeof(IRewindTimeControlListener).IsAssignableFrom(typeof(CloudPlatformV2Visual)), Is.True);
    }

    [Test]
    public void CloudPlatformVisualRestoresItsPresentationChannelFromTheGlobalFrame()
    {
        var managerObject = new GameObject("Cloud Visual Timeline Manager Test");
        var visualObject = new GameObject("Cloud Visual Timeline Entity Test");
        try
        {
            var manager = managerObject.AddComponent<TimeRewindManager>();
            var entity = visualObject.AddComponent<RewindEntity>();
            visualObject.AddComponent<RewindTransformStateChannel>();
            var visual = visualObject.AddComponent<CloudPlatformV2Visual>();
            manager.RegisterEntity(entity);

            visual.SetFacing(CloudPlatformV2Visual.Facing.Left);
            CaptureGlobalFrame(manager, 10);
            visual.SetFacing(CloudPlatformV2Visual.Facing.Right);
            RestoreGlobalFrame(manager, 10);

            Assert.That(visual.CurrentFacing, Is.EqualTo(CloudPlatformV2Visual.Facing.Left));
        }
        finally
        {
            Object.DestroyImmediate(visualObject);
            Object.DestroyImmediate(managerObject);
        }
    }

    [Test]
    public void KC062GeneratedSceneAssetExists()
    {
        const string scenePath = "Assets/KnowledgeChecks/Checks/KC062_TimeRewindAuthoritativeWorldState/Scenes/KC062_TimeRewindAuthoritativeWorldState.unity";
        Assert.That(UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEditor.SceneAsset>(scenePath), Is.Not.Null,
            "Build KC062 with Tools/KC062/Build Authoritative World State Scene before running this validation.");
    }

    [Test]
    public void ManagerNotifiesCentralizedTimeControlListenersWithoutRegisteringLegacyParticipants()
    {
        var managerObject = new GameObject("Global Time Control Manager Test");
        var entityObject = new GameObject("Global Time Control Entity Test");
        try
        {
            var manager = managerObject.AddComponent<TimeRewindManager>();
            var entity = entityObject.AddComponent<RewindEntity>();
            var probe = entityObject.AddComponent<TimeControlProbe>();
            manager.RegisterEntity(entity);

            manager.SetRewinding(true);
            manager.SetRewinding(false);

            Assert.That(probe.StartCount, Is.EqualTo(1));
            Assert.That(probe.EndCount, Is.EqualTo(1));
        }
        finally
        {
            Object.DestroyImmediate(entityObject);
            Object.DestroyImmediate(managerObject);
        }
    }

    [Test]
    public void RestorePhysicsIgnoreFilterKeepsAuxiliaryTriggerCollisionEnabledAndClearsTemporaryPairsOnResume()
    {
        var managerObject = new GameObject("Physics Ignore Filter Manager Test");
        var sourceObject = new GameObject("Physics Ignore Filter Source Test");
        var targetObject = new GameObject("Physics Ignore Filter Target Test");
        try
        {
            var manager = managerObject.AddComponent<TimeRewindManager>();
            var sourceEntity = sourceObject.AddComponent<RewindEntity>();
            sourceObject.AddComponent<RewindTransformStateChannel>();
            var sourceBodyCollider = sourceObject.AddComponent<BoxCollider2D>();
            var sourcePickupTrigger = sourceObject.AddComponent<CircleCollider2D>();
            sourcePickupTrigger.isTrigger = true;
            var provider = sourceObject.AddComponent<FilteredPhysicsIgnoreProvider>();

            var targetEntity = targetObject.AddComponent<RewindEntity>();
            targetObject.AddComponent<RewindTransformStateChannel>();
            var targetCollider = targetObject.AddComponent<BoxCollider2D>();
            manager.RegisterEntity(sourceEntity);
            manager.RegisterEntity(targetEntity);
            provider.TargetEntityId = targetEntity.EntityId;

            CaptureGlobalFrame(manager, 10);
            manager.SetRewinding(true);
            RestoreGlobalFrame(manager, 10);

            Assert.That(Physics2D.GetIgnoreCollision(sourceBodyCollider, targetCollider), Is.True);
            Assert.That(Physics2D.GetIgnoreCollision(sourcePickupTrigger, targetCollider), Is.False);

            manager.SetRewinding(false);
            Assert.That(Physics2D.GetIgnoreCollision(sourceBodyCollider, targetCollider), Is.False);
            Assert.That(Physics2D.GetIgnoreCollision(sourcePickupTrigger, targetCollider), Is.False);
        }
        finally
        {
            Object.DestroyImmediate(targetObject);
            Object.DestroyImmediate(sourceObject);
            Object.DestroyImmediate(managerObject);
        }
    }

    [Test]
    public void DirectRestoreBackwardNavigationAndForwardNavigationReachTheSameTargetState()
    {
        var direct = RestoreTargetThroughPath(RewindPath.Direct);
        var backward = RestoreTargetThroughPath(RewindPath.BackwardNavigation);
        var forward = RestoreTargetThroughPath(RewindPath.ForwardNavigation);

        Assert.That(backward, Is.EqualTo(direct));
        Assert.That(forward, Is.EqualTo(direct));
    }

    [Test]
    public void DeclarativeBusinessChannelsProvidePostRestoreDerivedSynchronization()
    {
        var declarativeTypes = new[]
        {
            typeof(PlayerController),
            typeof(AmbushRabbitEnemy),
            typeof(PipePlantEnemy),
            typeof(EnemyKeyState),
            typeof(PlayerKeyState),
            typeof(KeyPickup),
            typeof(KeyDoor),
            typeof(UsedKeyDrop),
            typeof(LeverSwitch2D)
        };

        for (var i = 0; i < declarativeTypes.Length; i++)
        {
            Assert.That(
                typeof(IRewindPostRestore).IsAssignableFrom(declarativeTypes[i]),
                Is.True,
                $"{declarativeTypes[i].Name} must rebuild derived state after global restore.");
        }
    }

    private static void CaptureGlobalFrame(TimeRewindManager manager, long frameId)
    {
        var method = typeof(TimeRewindManager).GetMethod(
            "CaptureGlobalStateFrame",
            BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(method, Is.Not.Null, "Missing global state capture method.");
        method.Invoke(manager, new object[] { frameId });
    }

    private static void CaptureTimelineFixedFrame(TimeRewindManager manager)
    {
        var method = typeof(TimeRewindManager).GetMethod(
            "FixedUpdate",
            BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(method, Is.Not.Null, "Missing timeline capture method.");
        method.Invoke(manager, null);
    }

    private static void RestoreGlobalFrame(TimeRewindManager manager, long frameId)
    {
        var method = typeof(TimeRewindManager).GetMethod(
            "RestoreTimelineFrame",
            BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(method, Is.Not.Null, "Missing global restore method.");
        method.Invoke(manager, new object[] { frameId });
    }

    private static string RestoreTargetThroughPath(RewindPath path)
    {
        var managerObject = new GameObject($"Global Path Manager {path}");
        var entityObject = new GameObject($"Global Path Entity {path}");
        try
        {
            var manager = managerObject.AddComponent<TimeRewindManager>();
            var entity = entityObject.AddComponent<RewindEntity>();
            entityObject.AddComponent<RewindTransformStateChannel>();
            var probe = entityObject.AddComponent<DirectRestoreProbe>();
            manager.RegisterEntity(entity);

            long targetFrameId = -1;
            long earliestFrameId = -1;
            for (var value = 0; value < 5; value++)
            {
                entityObject.transform.localPosition = new Vector3(10f + value, 0f, 0f);
                probe.Value = 10 + value;
                CaptureTimelineFixedFrame(manager);
                if (value == 0) earliestFrameId = manager.CurrentTimelineFrameId;
                if (value == 2) targetFrameId = manager.CurrentTimelineFrameId;
            }

            switch (path)
            {
                case RewindPath.Direct:
                    entityObject.transform.localPosition = new Vector3(99f, 0f, 0f);
                    probe.Value = 99;
                    Assert.That(manager.TryRestoreGlobalFrame(targetFrameId), Is.True);
                    break;
                case RewindPath.BackwardNavigation:
                    manager.SetRewinding(true);
                    InvokePrivate(manager, "ApplyTimeControlStep");
                    InvokePrivate(manager, "ApplyTimeControlStep");
                    break;
                case RewindPath.ForwardNavigation:
                    Assert.That(manager.TryRestoreGlobalFrame(earliestFrameId), Is.True);
                    SetPrivateField(manager, "currentTimeSpeed", 1);
                    InvokePrivate(manager, "ApplyTimeControlStep");
                    InvokePrivate(manager, "ApplyTimeControlStep");
                    break;
            }

            Assert.That(manager.CurrentTimelineFrameId, Is.EqualTo(targetFrameId));
            Assert.That(manager.TryInspectGlobalFrame(targetFrameId, out var inspection), Is.True);
            var entityInspection = inspection.Entities.Single(candidate => candidate.EntityId == entity.EntityId);
            var payloadSignature = string.Join(",", entityInspection.ResolvedChannels
                .OrderBy(channel => channel.ChannelId)
                .Select(channel => $"{channel.ChannelId}:{channel.Version}:{System.Convert.ToBase64String(channel.Payload)}"));
            // Each isolated fixture has a fresh logical world but shares the
            // process-wide monotonic EntityId allocator. Compare the target
            // entity's state and relationship structure, not that incidental
            // allocator value across fixtures.
            return $"{entityInspection.IsExist}|{payloadSignature}|{entityObject.transform.localPosition.x}|{probe.Value}|{probe.DerivedValue}";
        }
        finally
        {
            Object.DestroyImmediate(entityObject);
            Object.DestroyImmediate(managerObject);
        }
    }

    private static void InvokePrivate(TimeRewindManager manager, string methodName)
    {
        var method = typeof(TimeRewindManager).GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(method, Is.Not.Null, $"Missing private method '{methodName}'.");
        method.Invoke(manager, null);
    }

    private static void InvokePrivateMethod(object instance, string methodName)
    {
        var method = instance.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(method, Is.Not.Null, $"Missing private method '{methodName}'.");
        method.Invoke(instance, null);
    }

    private static void SetPrivateField(TimeRewindManager manager, string fieldName, object value)
    {
        var field = typeof(TimeRewindManager).GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(field, Is.Not.Null, $"Missing field '{fieldName}'.");
        field.SetValue(manager, value);
    }

    private static float ReadLocalPositionX(RewindResolvedEntityState state)
    {
        for (var i = 0; i < state.Channels.Count; i++)
        {
            if (state.Channels[i].ChannelId != "unity.transform/v1")
            {
                continue;
            }

            var reader = new RewindStateReader(new System.ArraySegment<byte>(state.Channels[i].Payload));
            return reader.ReadVector3().x;
        }

        Assert.Fail("The resolved entity has no transform channel.");
        return 0f;
    }

    private sealed class DirectRestoreProbe : MonoBehaviour, IRewindEntityStateChannel, IRewindPostRestore
    {
        public int Value;
        public int DerivedValue;

        public string ChannelId => "test.direct-restore-probe/v1";
        public int Version => 1;

        public void WriteFullState(RewindStateWriter writer)
        {
            writer.WriteInt32(Value);
        }

        public void ApplyFullState(ref RewindStateReader reader)
        {
            Value = reader.ReadInt32();
        }

        public void SynchronizeRewindDerivedState()
        {
            DerivedValue = Value * 2;
        }
    }

    private sealed class TimeControlProbe : MonoBehaviour, IRewindTimeControlListener
    {
        public int StartCount;
        public int EndCount;

        public void OnRewindTimeControlStarted()
        {
            StartCount++;
        }

        public void OnRewindTimeControlEnded()
        {
            EndCount++;
        }
    }

    private sealed class FilteredPhysicsIgnoreProvider : MonoBehaviour, IRewindPhysicsIgnoreRelationProvider, IRewindPhysicsIgnoreColliderFilter
    {
        public long TargetEntityId;

        public void CollectIgnoredEntityIds(System.Collections.Generic.List<long> destination)
        {
            if (TargetEntityId > 0)
            {
                destination.Add(TargetEntityId);
            }
        }

        public bool ShouldIgnoreRewindPhysicsCollision(Collider2D sourceCollider, Collider2D targetCollider)
        {
            return sourceCollider is BoxCollider2D && targetCollider is BoxCollider2D;
        }
    }

    private enum RewindPath
    {
        Direct,
        BackwardNavigation,
        ForwardNavigation
    }
}
