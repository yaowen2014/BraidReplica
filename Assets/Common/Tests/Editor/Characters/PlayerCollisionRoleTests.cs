using System.Reflection;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class PlayerCollisionRoleTests
{
    private const string PlayerPrefabPath = "Assets/Common/Prefabs/Characters/Player.prefab";
    private const string ClimbBoundsLayerName = "PlayerClimbBounds";

    [Test]
    public void ClimbBoundsUsesDedicatedLayerAndDoesNotCollideWithAnyGameplayLayer()
    {
        var climbBoundsLayer = LayerMask.NameToLayer(ClimbBoundsLayerName);
        Assert.That(climbBoundsLayer, Is.GreaterThanOrEqualTo(0), $"Missing layer '{ClimbBoundsLayerName}'.");

        for (var layer = 0; layer < 32; layer++)
        {
            Assert.That(
                Physics2D.GetIgnoreLayerCollision(climbBoundsLayer, layer),
                Is.True,
                $"{ClimbBoundsLayerName} must not physically interact with layer {layer}.");
        }

        var playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
        Assert.That(playerPrefab, Is.Not.Null);

        var climbBounds = playerPrefab.transform.Find("ClimbBounds");
        Assert.That(climbBounds, Is.Not.Null);
        Assert.That(climbBounds.gameObject.layer, Is.EqualTo(climbBoundsLayer));
        Assert.That(climbBounds.GetComponent<Collider2D>().isTrigger, Is.True);
    }

    [Test]
    public void CannonProjectileRecognizesOnlyPlayerBodyColliderAsPlayerHit()
    {
        var playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
        Assert.That(playerPrefab, Is.Not.Null);

        var player = PrefabUtility.InstantiatePrefab(playerPrefab) as GameObject;
        try
        {
            var bodyCollider = player.GetComponent<Collider2D>();
            var climbBoundsCollider = player.transform.Find("ClimbBounds").GetComponent<Collider2D>();
            Assert.That(bodyCollider, Is.Not.Null);
            Assert.That(climbBoundsCollider, Is.Not.Null);

            Assert.That(TryResolvePlayerHit(bodyCollider), Is.True);
            Assert.That(TryResolvePlayerHit(climbBoundsCollider), Is.False);
        }
        finally
        {
            Object.DestroyImmediate(player);
        }
    }

    [Test]
    public void ClimbBoundsStillFindsClimbableZonesThroughOverlapQuery()
    {
        var playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
        Assert.That(playerPrefab, Is.Not.Null);

        var player = PrefabUtility.InstantiatePrefab(playerPrefab) as GameObject;
        var climbZone = new GameObject("Climb Zone");
        try
        {
            player.transform.position = Vector3.zero;
            var zoneCollider = climbZone.AddComponent<BoxCollider2D>();
            zoneCollider.isTrigger = true;
            zoneCollider.size = new Vector2(4f, 4f);
            climbZone.AddComponent<ClimbableZone>();
            Physics2D.SyncTransforms();

            var climbBoundsCollider = player.transform.Find("ClimbBounds").GetComponent<Collider2D>();
            var overlapMethod = typeof(PlayerController).GetMethod(
                "OverlapClimbZones",
                BindingFlags.Instance | BindingFlags.NonPublic);
            var resultsField = typeof(PlayerController).GetField(
                "climbZoneOverlapResults",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(overlapMethod, Is.Not.Null);
            Assert.That(resultsField, Is.Not.Null);

            var hitCount = (int)overlapMethod.Invoke(
                player.GetComponent<PlayerController>(),
                new object[] { climbBoundsCollider.bounds });
            var results = (Collider2D[])resultsField.GetValue(player.GetComponent<PlayerController>());

            Assert.That(hitCount, Is.GreaterThan(0));
            Assert.That(
                results.Take(hitCount).Any(collider => collider == zoneCollider),
                Is.True,
                "The dedicated ClimbBounds layer must not prevent PlayerController from querying climb zones.");
        }
        finally
        {
            Object.DestroyImmediate(player);
            Object.DestroyImmediate(climbZone);
        }
    }

    private static bool TryResolvePlayerHit(Collider2D collider)
    {
        var method = typeof(CannonProjectile).GetMethod(
            "TryGetPlayer",
            BindingFlags.Static | BindingFlags.NonPublic);
        Assert.That(method, Is.Not.Null);

        var arguments = new object[] { collider, null };
        return (bool)method.Invoke(null, arguments);
    }
}
