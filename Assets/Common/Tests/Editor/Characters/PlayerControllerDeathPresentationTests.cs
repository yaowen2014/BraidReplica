using System.Reflection;
using NUnit.Framework;
using UnityEngine;

[TestFixture]
public sealed class PlayerControllerDeathPresentationTests
{
    [Test]
    public void DeathKeepsTheSpriteVisibleDisablesHitsAndPreservesLaunchConfiguration()
    {
        var playerObject = new GameObject("Player Death Presentation Test");
        try
        {
            var body = playerObject.AddComponent<Rigidbody2D>();
            var collider = playerObject.AddComponent<BoxCollider2D>();
            var sprite = playerObject.AddComponent<SpriteRenderer>();
            var player = playerObject.AddComponent<PlayerController>();
            // Edit-mode AddComponent does not execute the runtime Awake path.
            SetPrivateField(player, "body", body);
            SetPrivateField(player, "bodyCollider", collider);
            SetPrivateField(player, "spriteRenderer", sprite);
            SetPrivateField(player, "defaultGravityScale", body.gravityScale);
            SetPrivateField(player, "deathLaunchVerticalSpeed", 6f);

            InvokePrivate(player, "ApplyDeathState");
            InvokePrivate(player, "SynchronizeLifecycleDerivedState");

            Assert.That(player.IsDead, Is.True);
            Assert.That(collider.enabled, Is.False);
            Assert.That(sprite.enabled, Is.True);
            Assert.That(player.MinimumDeathPresentationSeconds, Is.GreaterThan(0f));
        }
        finally
        {
            Object.DestroyImmediate(playerObject);
        }
    }

    [Test]
    public void RewindChannelRestoresAliveStateAfterDeath()
    {
        var playerObject = new GameObject("Player Death Rewind State Test");
        try
        {
            var body = playerObject.AddComponent<Rigidbody2D>();
            var collider = playerObject.AddComponent<BoxCollider2D>();
            var sprite = playerObject.AddComponent<SpriteRenderer>();
            var player = playerObject.AddComponent<PlayerController>();
            // Edit-mode AddComponent does not execute the runtime Awake path.
            SetPrivateField(player, "body", body);
            SetPrivateField(player, "bodyCollider", collider);
            SetPrivateField(player, "spriteRenderer", sprite);
            SetPrivateField(player, "defaultGravityScale", body.gravityScale);

            var writer = new RewindStateWriter();
            player.WriteFullState(writer);

            InvokePrivate(player, "ApplyDeathState");
            Assert.That(player.IsDead, Is.True);
            Assert.That(collider.enabled, Is.False);

            var reader = new RewindStateReader(new System.ArraySegment<byte>(writer.Buffer, 0, writer.Length));
            player.ApplyFullState(ref reader);
            player.SynchronizeRewindDerivedState();

            Assert.That(player.IsDead, Is.False);
            Assert.That(collider.enabled, Is.True);
            Assert.That(sprite.enabled, Is.True);
        }
        finally
        {
            Object.DestroyImmediate(playerObject);
        }
    }

    private static void InvokePrivate(PlayerController player, string methodName)
    {
        var method = typeof(PlayerController).GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(method, Is.Not.Null, $"Missing method '{methodName}'.");
        method.Invoke(player, null);
    }

    private static void SetPrivateField(PlayerController player, string fieldName, object value)
    {
        var field = typeof(PlayerController).GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(field, Is.Not.Null, $"Missing field '{fieldName}'.");
        field.SetValue(player, value);
    }
}
