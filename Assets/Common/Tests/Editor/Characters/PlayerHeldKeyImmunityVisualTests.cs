using NUnit.Framework;
using UnityEngine;

public sealed class PlayerHeldKeyImmunityVisualTests
{
    [Test]
    public void SetIgnoreTimeRewindEffect_AppliesOnlyToHeldKeyVisual()
    {
        var player = CreatePlayer(out var heldKey);
        try
        {
            var visual = player.GetComponent<PlayerHeldKeyVisual>();
            visual.SetIgnoreTimeRewindEffect(true);

            Assert.That(player.GetComponent<IgnoreTimeRewind>(), Is.Null);
            Assert.That(heldKey.GetComponent<IgnoreTimeRewind>(), Is.Null);
            Assert.That(heldKey.GetComponent<IgnoreTimeRewindVisual>(), Is.Not.Null);
        }
        finally
        {
            Object.DestroyImmediate(player);
        }
    }

    [Test]
    public void SetIgnoreTimeRewindEffect_DisablingRestoresHeldKeyVisualState()
    {
        var player = CreatePlayer(out var heldKey);
        try
        {
            var visual = player.GetComponent<PlayerHeldKeyVisual>();
            visual.SetIgnoreTimeRewindEffect(true);
            visual.SetIgnoreTimeRewindEffect(false);

            var immunityVisual = heldKey.GetComponent<IgnoreTimeRewindVisual>();
            Assert.That(immunityVisual, Is.Not.Null);
            Assert.That(immunityVisual.enabled, Is.False);
        }
        finally
        {
            Object.DestroyImmediate(player);
        }
    }

    [Test]
    public void PlayerKeyState_ImmuneKeySynchronizesHeldKeyEffectWithoutMakingPlayerImmune()
    {
        var player = CreatePlayer(out var heldKey);
        try
        {
            var keyState = player.AddComponent<PlayerKeyState>();

            Assert.That(keyState.TryAcquireKey(true), Is.True);
            Assert.That(player.GetComponent<IgnoreTimeRewind>(), Is.Null);
            Assert.That(heldKey.GetComponent<IgnoreTimeRewindVisual>(), Is.Not.Null);

            Assert.That(keyState.TryConsumeKey(out var consumedIgnoreTimeRewind), Is.True);
            Assert.That(consumedIgnoreTimeRewind, Is.True);
            Assert.That(heldKey.GetComponent<IgnoreTimeRewindVisual>().enabled, Is.False);
        }
        finally
        {
            Object.DestroyImmediate(player);
        }
    }

    private static GameObject CreatePlayer(out GameObject heldKey)
    {
        var player = new GameObject("Player");
        var handSocket = new GameObject("HandSocket");
        handSocket.transform.SetParent(player.transform);
        heldKey = new GameObject("HeldKeyVisual");
        heldKey.transform.SetParent(handSocket.transform);
        heldKey.AddComponent<SpriteRenderer>();
        player.AddComponent<PlayerHeldKeyVisual>();
        player.AddComponent<Rigidbody2D>();
        player.AddComponent<BoxCollider2D>();
        player.AddComponent<PlayerController>();
        return player;
    }
}
