using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class RewindEntityLifecycleIntegrationTests
{
    [Test]
    public void MissingRuntimeEntityIsRebuiltThenDeactivatedFromTargetLifecycleState()
    {
        var managerObject = new GameObject("Rewind Lifecycle Manager Test");
        var manager = managerObject.AddComponent<TimeRewindManager>();
        var factory = new TestFactory();
        try
        {
            InvokePrivate(manager, "Awake");
            manager.RegisterEntityFactory("test.factory", factory);
            manager.HistoryStore.GlobalTimeline.CaptureKeyframe(0, new[]
            {
                new RewindEntitySnapshot(
                    55,
                    isExist: true,
                    null,
                    new RebuildRecipe("test.factory", "test.asset"),
                    System.Array.Empty<RewindChannelState>())
            });
            manager.HistoryStore.GlobalTimeline.CaptureDifference(1, null, new[]
            {
                new RewindEntityLifecycleChange(1, 55, RewindEntityLifecycleKind.Destroyed)
            });

            InvokePrivate(manager, "RestoreGlobalEntityLifecycle", 0L);

            Assert.That(factory.CreatedCount, Is.EqualTo(1));
            Assert.That(manager.EntityRegistry.TryGetEntity(55, out var rebuilt), Is.True);
            Assert.That(rebuilt.gameObject.activeSelf, Is.True);

            InvokePrivate(manager, "RestoreGlobalEntityLifecycle", 1L);

            Assert.That(rebuilt.gameObject.activeSelf, Is.False);
            Assert.That(factory.ReleasedCount, Is.EqualTo(1));
        }
        finally
        {
            if (factory.LastCreated != null)
            {
                Object.DestroyImmediate(factory.LastCreated.gameObject);
            }

            Object.DestroyImmediate(managerObject);
        }
    }

    [Test]
    public void DestroyedFactoryOwnedEntityIsCapturedAsDestroyedAndRebuiltFromItsHistoricalRecipe()
    {
        var managerObject = new GameObject("Destroyed Runtime Entity Manager Test");
        var originalObject = new GameObject("Destroyed Runtime Entity");
        var manager = managerObject.AddComponent<TimeRewindManager>();
        var factory = new TestFactory();
        RewindEntity originalEntity = null;
        try
        {
            InvokePrivate(manager, "Awake");
            manager.RegisterEntityFactory("test.factory", factory);
            originalEntity = originalObject.AddComponent<RewindEntity>();
            originalObject.AddComponent<RewindTransformStateChannel>();
            ConfigureRuntimeRebuildRecipe(originalEntity, new RebuildRecipe("test.factory", "test.asset"));
            manager.RegisterEntity(originalEntity);
            var historicalEntityId = originalEntity.EntityId;

            InvokePrivate(manager, "CaptureGlobalStateFrame", 0L);
            Object.DestroyImmediate(originalObject);
            InvokePrivate(manager, "CaptureGlobalStateFrame", 1L);

            InvokePrivate(manager, "RestoreGlobalEntityLifecycle", 0L);

            Assert.That(factory.CreatedCount, Is.EqualTo(1));
            Assert.That(manager.EntityRegistry.TryGetEntity(historicalEntityId, out var rebuilt), Is.True);
            Assert.That(rebuilt.EntityId, Is.EqualTo(historicalEntityId));
            Assert.That(rebuilt.gameObject.activeSelf, Is.True);

            InvokePrivate(manager, "RestoreGlobalEntityLifecycle", 1L);
            Assert.That(rebuilt.gameObject.activeSelf, Is.False);
        }
        finally
        {
            if (originalEntity != null)
            {
                Object.DestroyImmediate(originalEntity.gameObject);
            }

            if (factory.LastCreated != null)
            {
                Object.DestroyImmediate(factory.LastCreated.gameObject);
            }

            Object.DestroyImmediate(managerObject);
        }
    }

    [Test]
    public void MissingEntityDoesNotUseHistoricalGameObjectReferenceAsARebuildSource()
    {
        var managerObject = new GameObject("Rewind Lifecycle Manager Reference Test");
        var historicalObject = new GameObject("Historical Reference Only");
        var historicalEntity = historicalObject.AddComponent<RewindEntity>();
        var manager = managerObject.AddComponent<TimeRewindManager>();
        try
        {
            InvokePrivate(manager, "Awake");
            manager.HistoryStore.GlobalTimeline.CaptureKeyframe(0, new[]
            {
                new RewindEntitySnapshot(
                    56,
                    isExist: true,
                    historicalEntity,
                    default,
                    System.Array.Empty<RewindChannelState>())
            });

            LogAssert.Expect(LogType.Error,
                "Time rewind could not materialize EntityId 56. Register a factory for '' or an explicit scene binding for ''.");
            InvokePrivate(manager, "RestoreGlobalEntityLifecycle", 0L);

            Assert.That(manager.EntityRegistry.TryGetEntity(56, out _), Is.False);
            Assert.That(historicalObject.activeSelf, Is.True);
        }
        finally
        {
            Object.DestroyImmediate(historicalObject);
            Object.DestroyImmediate(managerObject);
        }
    }

    private static void InvokePrivate(TimeRewindManager manager, string methodName, params object[] arguments)
    {
        var method = typeof(TimeRewindManager).GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(method, Is.Not.Null, $"Missing private method {methodName}.");
        method.Invoke(manager, arguments);
    }

    private static void ConfigureRuntimeRebuildRecipe(RewindEntity entity, RebuildRecipe recipe)
    {
        var method = typeof(RewindEntity).GetMethod(
            "ConfigureRuntimeRebuildRecipe",
            BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(method, Is.Not.Null, "Missing runtime rebuild recipe configuration.");
        method.Invoke(entity, new object[] { recipe });
    }

    private sealed class TestFactory : IRewindEntityFactory
    {
        public int CreatedCount { get; private set; }
        public int ReleasedCount { get; private set; }
        public RewindEntity LastCreated { get; private set; }

        public RewindEntity Create(in RebuildRecipe recipe)
        {
            var gameObject = new GameObject("Factory Entity");
            LastCreated = gameObject.AddComponent<RewindEntity>();
            gameObject.AddComponent<RewindTransformStateChannel>();
            gameObject.SetActive(false);
            CreatedCount++;
            return LastCreated;
        }

        public void Release(RewindEntity entity)
        {
            ReleasedCount++;
            if (entity != null)
            {
                entity.gameObject.SetActive(false);
            }
        }
    }
}
