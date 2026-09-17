using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class ItemCollisionLayerTests
{
    private const string PlayerPrefabPath = "Assets/Common/Prefabs/Characters/Player.prefab";
    private const string PatrolEnemyPrefabPath = "Assets/Common/Prefabs/Characters/PatrolEnemy.prefab";
    private const string RabbitEnemyPrefabPath = "Assets/Common/Prefabs/Characters/AmbushRabbitEnemy.prefab";
    private const string ProjectilePrefabPath = "Assets/Common/Prefabs/Projectiles/CannonProjectile.prefab";
    private const string KeyPrefabPath = "Assets/Common/Prefabs/Interactables/Key.prefab";
    private const string UsedKeyPrefabPath = "Assets/Common/Prefabs/Interactables/UsedKey.prefab";

    [Test]
    public void Physics2DLayerMatrixKeepsPlayerEnemyCollisionAndEnemyEntityIsolation()
    {
        var playerLayer = RequireLayer("Player");
        var enemyLayer = RequireLayer("Enemy");
        var itemsLayer = RequireLayer("Items");
        var staticEnvironmentLayer = LayerMask.NameToLayer("Default");

        Assert.That(Physics2D.GetIgnoreLayerCollision(playerLayer, enemyLayer), Is.False);
        Assert.That(Physics2D.GetIgnoreLayerCollision(enemyLayer, enemyLayer), Is.True);
        Assert.That(Physics2D.GetIgnoreLayerCollision(itemsLayer, itemsLayer), Is.True);

        // Item triggers must remain contactable; their solid colliders apply the
        // Player/Enemy exclusion locally instead of disabling these matrix pairs.
        Assert.That(Physics2D.GetIgnoreLayerCollision(itemsLayer, playerLayer), Is.False);
        Assert.That(Physics2D.GetIgnoreLayerCollision(itemsLayer, enemyLayer), Is.False);

        Assert.That(Physics2D.GetIgnoreLayerCollision(playerLayer, staticEnvironmentLayer), Is.False);
        Assert.That(Physics2D.GetIgnoreLayerCollision(enemyLayer, staticEnvironmentLayer), Is.False);
        Assert.That(Physics2D.GetIgnoreLayerCollision(itemsLayer, staticEnvironmentLayer), Is.False);
    }

    [Test]
    public void PrefabsUseTheItemCollisionLayerContract()
    {
        var playerLayer = RequireLayer("Player");
        var enemyLayer = RequireLayer("Enemy");
        var itemsLayer = RequireLayer("Items");
        var dynamicMask = (1 << playerLayer) | (1 << enemyLayer);

        Assert.That(LoadPrefab(PlayerPrefabPath).layer, Is.EqualTo(playerLayer));
        Assert.That(LoadPrefab(PatrolEnemyPrefabPath).layer, Is.EqualTo(enemyLayer));
        Assert.That(LoadPrefab(RabbitEnemyPrefabPath).layer, Is.EqualTo(enemyLayer));

        var key = LoadPrefab(KeyPrefabPath);
        Assert.That(key.layer, Is.EqualTo(itemsLayer));
        var keySolidCollider = key.GetComponents<Collider2D>().Single(collider => !collider.isTrigger);
        var keyPickupTrigger = key.GetComponents<Collider2D>().Single(collider => collider.isTrigger);
        Assert.That(keySolidCollider.excludeLayers.value & dynamicMask, Is.EqualTo(dynamicMask));
        Assert.That(keyPickupTrigger.excludeLayers.value & dynamicMask, Is.Zero);

        var usedKey = LoadPrefab(UsedKeyPrefabPath);
        Assert.That(usedKey.layer, Is.EqualTo(itemsLayer));
        var usedKeyCollider = usedKey.GetComponent<Collider2D>();
        Assert.That(usedKeyCollider.isTrigger, Is.False);
        Assert.That(usedKeyCollider.excludeLayers.value & dynamicMask, Is.EqualTo(dynamicMask));
    }

    [Test]
    public void CannonProjectileOverridesEnemyIsolationForItsTriggerOnly()
    {
        var enemyLayer = RequireLayer("Enemy");
        var projectile = LoadPrefab(ProjectilePrefabPath);
        Assert.That(projectile.layer, Is.EqualTo(enemyLayer));

        var trigger = projectile.GetComponents<Collider2D>().Single(collider => collider.isTrigger);
        Assert.That(trigger.includeLayers.value & (1 << enemyLayer), Is.Not.Zero);
        Assert.That(projectile.GetComponent<Rigidbody2D>().includeLayers.value, Is.Zero);
    }

    [Test]
    public void KeyImplementationsNoLongerProvidePairwiseRewindCollisionIgnores()
    {
        Assert.That(typeof(IRewindPhysicsIgnoreRelationProvider).IsAssignableFrom(typeof(KeyPickup)), Is.False);
        Assert.That(typeof(IRewindPhysicsIgnoreColliderFilter).IsAssignableFrom(typeof(KeyPickup)), Is.False);
        Assert.That(typeof(IRewindPhysicsIgnoreRelationProvider).IsAssignableFrom(typeof(UsedKeyDrop)), Is.False);
    }

    private static int RequireLayer(string name)
    {
        var layer = LayerMask.NameToLayer(name);
        Assert.That(layer, Is.GreaterThanOrEqualTo(0), $"Missing required layer '{name}'.");
        return layer;
    }

    private static GameObject LoadPrefab(string path)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        Assert.That(prefab, Is.Not.Null, $"Missing prefab at '{path}'.");
        return prefab;
    }
}
