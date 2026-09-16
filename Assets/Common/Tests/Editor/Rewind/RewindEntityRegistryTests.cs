using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public sealed class RewindEntityRegistryTests
{
    [Test]
    public void RegisterAssignsOneStableIdPerLogicalGameObject()
    {
        var gameObject = new GameObject("Rewind Entity Test");
        try
        {
            var entity = gameObject.AddComponent<RewindEntity>();
            var registry = new RewindEntityRegistry();

            var first = registry.Register(entity);
            var second = registry.Register(entity);

            Assert.That(first, Is.EqualTo(1));
            Assert.That(second, Is.EqualTo(first));
            Assert.That(entity.EntityId, Is.EqualTo(first));
            Assert.That(registry.TryGetGameObject(first, out var resolved), Is.True);
            Assert.That(resolved, Is.EqualTo(gameObject));
        }
        finally
        {
            Object.DestroyImmediate(gameObject);
        }
    }

    [Test]
    public void RegistryCanResolveAComponentThroughEntityId()
    {
        var gameObject = new GameObject("Rewind Entity Component Test");
        try
        {
            var entity = gameObject.AddComponent<RewindEntity>();
            var body = gameObject.AddComponent<Rigidbody2D>();
            var registry = new RewindEntityRegistry();
            var entityId = registry.Register(entity);

            Assert.That(registry.TryGetComponent<Rigidbody2D>(entityId, out var resolved), Is.True);
            Assert.That(resolved, Is.EqualTo(body));
        }
        finally
        {
            Object.DestroyImmediate(gameObject);
        }
    }

    [Test]
    public void RegisterAtIdRebindsFactoryOutputsToTheHistoricalIdentity()
    {
        var gameObject = new GameObject("Rewind Factory Result Test");
        try
        {
            var entity = gameObject.AddComponent<RewindEntity>();
            var registry = new RewindEntityRegistry();
            var temporaryId = registry.Register(entity);

            var restoredId = registry.RegisterAtId(entity, 42);

            Assert.That(temporaryId, Is.EqualTo(1));
            Assert.That(restoredId, Is.EqualTo(42));
            Assert.That(entity.EntityId, Is.EqualTo(42));
            Assert.That(registry.TryGetEntity(temporaryId, out _), Is.False);
            Assert.That(registry.TryGetEntity(restoredId, out var resolved), Is.True);
            Assert.That(resolved, Is.EqualTo(entity));
        }
        finally
        {
            Object.DestroyImmediate(gameObject);
        }
    }

    [Test]
    public void ExplicitSceneBindingKeyProducesTheSameIdIndependentOfRegistrationOrder()
    {
        var firstObject = new GameObject("First Scene Entity");
        var secondObject = new GameObject("Second Scene Entity");
        var runtimeObject = new GameObject("Runtime Entity");
        try
        {
            var first = firstObject.AddComponent<RewindEntity>();
            var second = secondObject.AddComponent<RewindEntity>();
            SetSceneBindingKey(first, "world3/room-a/door-01");
            SetSceneBindingKey(second, "world3/room-a/door-01");

            var firstRegistry = new RewindEntityRegistry();
            var firstId = firstRegistry.Register(first);
            var runtimeId = firstRegistry.Register(runtimeObject.AddComponent<RewindEntity>());

            var secondRegistry = new RewindEntityRegistry();
            var secondId = secondRegistry.Register(second);

            Assert.That(secondId, Is.EqualTo(firstId));
            Assert.That(firstId, Is.GreaterThan(1L << 62));
            Assert.That(runtimeId, Is.EqualTo(1));
        }
        finally
        {
            Object.DestroyImmediate(firstObject);
            Object.DestroyImmediate(secondObject);
            Object.DestroyImmediate(runtimeObject);
        }
    }

    private static void SetSceneBindingKey(RewindEntity entity, string value)
    {
        var field = typeof(RewindEntity).GetField("sceneBindingKey", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(field, Is.Not.Null);
        field.SetValue(entity, value);
    }
}
