using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

[TestFixture]
public sealed class RewindToImmuneCollisionTests
{
    private const int EnemyLayer = 6;

    [Test]
    public void TimeControlLeavesImmuneRigidbodiesSimulatedAndFreezesRewindBodies()
    {
        var managerObject = new GameObject("Rewind Collision Manager Test");
        var immuneObject = new GameObject("Immune Rigidbody Test");
        var rewindObject = new GameObject("Rewind Rigidbody Test");
        try
        {
            var manager = managerObject.AddComponent<TimeRewindManager>();
            var immuneEntity = immuneObject.AddComponent<RewindEntity>();
            var immuneBody = immuneObject.AddComponent<Rigidbody2D>();
            immuneBody.simulated = true;
            immuneObject.AddComponent<RewindRigidbody2DStateChannel>();
            immuneObject.AddComponent<IgnoreTimeRewind>();
            manager.RegisterEntity(immuneEntity);

            var rewindEntity = rewindObject.AddComponent<RewindEntity>();
            var rewindBody = rewindObject.AddComponent<Rigidbody2D>();
            rewindBody.simulated = true;
            rewindObject.AddComponent<RewindRigidbody2DStateChannel>();
            manager.RegisterEntity(rewindEntity);

            manager.SetRewinding(true);

            Assert.That(immuneBody.simulated, Is.True);
            Assert.That(rewindBody.simulated, Is.False);
        }
        finally
        {
            Object.DestroyImmediate(rewindObject);
            Object.DestroyImmediate(immuneObject);
            Object.DestroyImmediate(managerObject);
        }
    }

    [Test]
    public void RestoredSourceOnlyChangesImmuneTargetAndDispatchesOnContactEnter()
    {
        var managerObject = new GameObject("Cross Time Collision Manager Test");
        var sourceObject = new GameObject("Restored Collision Source Test");
        var targetObject = new GameObject("Immune Collision Target Test");
        try
        {
            var manager = managerObject.AddComponent<TimeRewindManager>();
            var sourceEntity = sourceObject.AddComponent<RewindEntity>();
            sourceObject.AddComponent<RewindTransformStateChannel>();
            var sourceCollider = sourceObject.AddComponent<BoxCollider2D>();
            sourceCollider.isTrigger = true;
            var source = sourceObject.AddComponent<TestCollisionSource>();
            source.SourceState = 17;
            manager.RegisterEntity(sourceEntity);

            var targetEntity = targetObject.AddComponent<RewindEntity>();
            var targetBody = targetObject.AddComponent<Rigidbody2D>();
            targetBody.simulated = true;
            var targetCollider = targetObject.AddComponent<BoxCollider2D>();
            targetObject.AddComponent<IgnoreTimeRewind>();
            var target = targetObject.AddComponent<TestImmuneTarget>();
            manager.RegisterEntity(targetEntity);

            CaptureGlobalFrame(manager, 10);
            Assert.That(manager.TryRestoreGlobalFrame(10), Is.True);

            Assert.That(target.HitCount, Is.EqualTo(1));
            Assert.That(source.SourceState, Is.EqualTo(17));
            Assert.That(source.CollisionCount, Is.EqualTo(1));

            Assert.That(manager.TryRestoreGlobalFrame(10), Is.True);
            Assert.That(target.HitCount, Is.EqualTo(1));

            targetObject.transform.position = Vector3.right * 10f;
            Assert.That(manager.TryRestoreGlobalFrame(10), Is.True);
            targetObject.transform.position = Vector3.zero;
            Assert.That(manager.TryRestoreGlobalFrame(10), Is.True);
            Assert.That(target.HitCount, Is.EqualTo(2));
            Assert.That(source.SourceState, Is.EqualTo(17));
            Assert.That(targetCollider.enabled, Is.True);
        }
        finally
        {
            Object.DestroyImmediate(targetObject);
            Object.DestroyImmediate(sourceObject);
            Object.DestroyImmediate(managerObject);
        }
    }

    [Test]
    public void RestoredSourceDoesNotDispatchToNonImmuneTarget()
    {
        var managerObject = new GameObject("Non Immune Collision Manager Test");
        var sourceObject = new GameObject("Non Immune Source Test");
        var targetObject = new GameObject("Non Immune Target Test");
        try
        {
            var manager = managerObject.AddComponent<TimeRewindManager>();
            var sourceEntity = sourceObject.AddComponent<RewindEntity>();
            sourceObject.AddComponent<RewindTransformStateChannel>();
            sourceObject.AddComponent<BoxCollider2D>().isTrigger = true;
            var source = sourceObject.AddComponent<TestCollisionSource>();
            manager.RegisterEntity(sourceEntity);

            var targetEntity = targetObject.AddComponent<RewindEntity>();
            targetObject.AddComponent<Rigidbody2D>();
            targetObject.AddComponent<BoxCollider2D>();
            var target = targetObject.AddComponent<TestImmuneTarget>();
            manager.RegisterEntity(targetEntity);

            CaptureGlobalFrame(manager, 10);
            Assert.That(manager.TryRestoreGlobalFrame(10), Is.True);
            Assert.That(source.CollisionCount, Is.EqualTo(0));
            Assert.That(target.HitCount, Is.EqualTo(0));
        }
        finally
        {
            Object.DestroyImmediate(targetObject);
            Object.DestroyImmediate(sourceObject);
            Object.DestroyImmediate(managerObject);
        }
    }

    [Test]
    public void RestoredSourceDispatchesWhenItsColliderIncludesTheTargetLayer()
    {
        // 本仓库的 Enemy 层之间在 Layer Collision Matrix 里是关闭的。CannonProjectile
        // 靠碰撞体上的 includeLayers = Enemy 才能在普通游戏里命中敌人，回溯派发必须
        // 给出同样的结论，否则免疫敌人会在回溯期“打不死”（Issue #226）。
        Assert.That(Physics2D.GetIgnoreLayerCollision(EnemyLayer, EnemyLayer), Is.True,
            "测试前提：Enemy 层之间在 Layer Collision Matrix 中是关闭的。");

        var managerObject = new GameObject("Include Layer Manager Test");
        var sourceObject = new GameObject("Include Layer Source Test");
        var targetObject = new GameObject("Include Layer Target Test");
        try
        {
            var manager = managerObject.AddComponent<TimeRewindManager>();
            var sourceEntity = sourceObject.AddComponent<RewindEntity>();
            sourceObject.AddComponent<RewindTransformStateChannel>();
            sourceObject.layer = EnemyLayer;
            var sourceCollider = sourceObject.AddComponent<BoxCollider2D>();
            sourceCollider.isTrigger = true;
            sourceCollider.includeLayers = new LayerMask { value = 1 << EnemyLayer };
            sourceObject.AddComponent<TestCollisionSource>();
            manager.RegisterEntity(sourceEntity);

            var targetEntity = targetObject.AddComponent<RewindEntity>();
            targetObject.AddComponent<Rigidbody2D>();
            targetObject.layer = EnemyLayer;
            targetObject.AddComponent<BoxCollider2D>();
            targetObject.AddComponent<IgnoreTimeRewind>();
            var target = targetObject.AddComponent<TestImmuneTarget>();
            manager.RegisterEntity(targetEntity);

            CaptureGlobalFrame(manager, 11);
            Assert.That(manager.TryRestoreGlobalFrame(11), Is.True);

            Assert.That(target.HitCount, Is.EqualTo(1));
        }
        finally
        {
            Object.DestroyImmediate(targetObject);
            Object.DestroyImmediate(sourceObject);
            Object.DestroyImmediate(managerObject);
        }
    }

    [Test]
    public void RestoredSourceSkipsLayerPairThatTheMatrixDisables()
    {
        Assert.That(Physics2D.GetIgnoreLayerCollision(EnemyLayer, EnemyLayer), Is.True,
            "测试前提：Enemy 层之间在 Layer Collision Matrix 中是关闭的。");

        var managerObject = new GameObject("Matrix Guard Manager Test");
        var sourceObject = new GameObject("Matrix Guard Source Test");
        var targetObject = new GameObject("Matrix Guard Target Test");
        try
        {
            var manager = managerObject.AddComponent<TimeRewindManager>();
            var sourceEntity = sourceObject.AddComponent<RewindEntity>();
            sourceObject.AddComponent<RewindTransformStateChannel>();
            sourceObject.layer = EnemyLayer;
            var sourceCollider = sourceObject.AddComponent<BoxCollider2D>();
            sourceCollider.isTrigger = true;
            sourceObject.AddComponent<TestCollisionSource>();
            manager.RegisterEntity(sourceEntity);

            var targetEntity = targetObject.AddComponent<RewindEntity>();
            targetObject.AddComponent<Rigidbody2D>();
            targetObject.layer = EnemyLayer;
            targetObject.AddComponent<BoxCollider2D>();
            targetObject.AddComponent<IgnoreTimeRewind>();
            var target = targetObject.AddComponent<TestImmuneTarget>();
            manager.RegisterEntity(targetEntity);

            CaptureGlobalFrame(manager, 12);
            Assert.That(manager.TryRestoreGlobalFrame(12), Is.True);

            Assert.That(target.HitCount, Is.EqualTo(0));
        }
        finally
        {
            Object.DestroyImmediate(targetObject);
            Object.DestroyImmediate(sourceObject);
            Object.DestroyImmediate(managerObject);
        }
    }

    [Test]
    public void RealCannonProjectileAndPatrolEnemyPairPassesTheLayerGate()
    {
        // 真实资产口径：炮弹与巡逻敌人同在 Enemy 层，矩阵关闭，只有炮弹碰撞体上的
        // includeLayers 覆盖能让这一对在普通游戏里接触。EditMode 下 EnemyPatrol.Die()
        // 因 !Application.isPlaying 直接返回，因此这里断言“准入门槛通过”，死亡结果由
        // Play 模式探针与人工回溯验收覆盖。
        var projectilePrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/Common/Prefabs/Projectiles/CannonProjectile.prefab");
        var enemyPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/Common/Prefabs/Characters/PatrolEnemy.prefab");
        Assert.That(projectilePrefab, Is.Not.Null);
        Assert.That(enemyPrefab, Is.Not.Null);

        var projectileObject = Object.Instantiate(projectilePrefab);
        var enemyObject = Object.Instantiate(enemyPrefab);
        try
        {
            var projectileCollider = projectileObject.GetComponent<Collider2D>();
            var enemyCollider = enemyObject.GetComponent<Collider2D>();
            Assert.That(projectileCollider, Is.Not.Null);
            Assert.That(enemyCollider, Is.Not.Null);
            Assert.That(projectileObject.layer, Is.EqualTo(enemyObject.layer),
                "真实资产：炮弹与巡逻敌人同层。");
            Assert.That(Physics2D.GetIgnoreLayerCollision(projectileObject.layer, enemyObject.layer), Is.True,
                "真实资产：该层对在矩阵里是关闭的，命中只依赖 includeLayers 覆盖。");

            var gate = typeof(TimeRewindManager).GetMethod(
                "AllowsLayerContact",
                BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(gate, Is.Not.Null);
            Assert.That((bool)gate.Invoke(null, new object[] { projectileCollider, enemyCollider }), Is.True);
            Assert.That((bool)gate.Invoke(null, new object[] { enemyCollider, enemyCollider }), Is.False);
        }
        finally
        {
            Object.DestroyImmediate(enemyObject);
            Object.DestroyImmediate(projectileObject);
        }
    }

    [Test]
    public void ProjectileAndDeadlySurfaceOnlyApplyTheirRewindEffectsToImmuneTargets()
    {
        var projectileObject = new GameObject("Projectile Collision Source Test");
        var deadlyObject = new GameObject("Deadly Surface Collision Source Test");
        var targetObject = new GameObject("Immune Enemy Target Test");
        try
        {
            projectileObject.AddComponent<Rigidbody2D>();
            projectileObject.AddComponent<BoxCollider2D>().isTrigger = true;
            var projectile = projectileObject.AddComponent<CannonProjectile>();
            var projectileBody = projectileObject.GetComponent<Rigidbody2D>();
            projectileBody.linearVelocity = new Vector2(3f, 0f);

            var deadlyBody = deadlyObject.AddComponent<Rigidbody2D>();
            deadlyObject.AddComponent<BoxCollider2D>();
            var deadlySurface = deadlyObject.AddComponent<DeadlySurface>();
            deadlyBody.position = new Vector2(4f, 0f);

            targetObject.AddComponent<Rigidbody2D>();
            var targetCollider = targetObject.AddComponent<BoxCollider2D>();
            targetObject.AddComponent<IgnoreTimeRewind>();
            var target = targetObject.AddComponent<TestImmuneEnemy>();

            ((IRewindToImmuneCollisionSource)projectile).ApplyRewindToImmuneCollision(targetCollider);

            Assert.That(target.IsDead, Is.True);
            Assert.That(projectile.IsActiveInTimeline, Is.True);
            Assert.That(projectileBody.linearVelocity, Is.EqualTo(new Vector2(3f, 0f)));

            target.ResetDeath();
            ((IRewindToImmuneCollisionSource)deadlySurface).ApplyRewindToImmuneCollision(targetCollider);

            Assert.That(target.IsDead, Is.True);
            Assert.That(deadlyBody.position, Is.EqualTo(new Vector2(4f, 0f)));
        }
        finally
        {
            Object.DestroyImmediate(targetObject);
            Object.DestroyImmediate(deadlyObject);
            Object.DestroyImmediate(projectileObject);
        }
    }

    private static void CaptureGlobalFrame(TimeRewindManager manager, long frameId)
    {
        var method = typeof(TimeRewindManager).GetMethod(
            "CaptureGlobalStateFrame",
            BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(method, Is.Not.Null);
        method.Invoke(manager, new object[] { frameId });

        var frameIds = typeof(TimeRewindManager).GetField(
            "timelineFrameIds",
            BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(manager) as List<long>;
        Assert.That(frameIds, Is.Not.Null);
        frameIds.Add(frameId);
    }

    public sealed class TestCollisionSource : MonoBehaviour, IRewindToImmuneCollisionSource
    {
        public int SourceState { get; set; }
        public int CollisionCount { get; private set; }

        public void CollectRewindToImmuneCollisionColliders(List<Collider2D> destination)
        {
            var collider = GetComponent<Collider2D>();
            if (collider != null)
            {
                destination.Add(collider);
            }
        }

        public void ApplyRewindToImmuneCollision(Collider2D immuneTarget)
        {
            var target = immuneTarget.GetComponent<TestImmuneTarget>();
            if (target == null)
            {
                return;
            }

            CollisionCount++;
            target.HitCount++;
        }
    }

    public sealed class TestImmuneTarget : MonoBehaviour
    {
        public int HitCount { get; set; }
    }

    public sealed class TestImmuneEnemy : CommonEnemyBehaviour
    {
        private bool isDead;

        public override bool IsDead => isDead;

        public override bool MatchesInteractionCollider(Collider2D collider) => collider != null && collider.GetComponentInParent<TestImmuneEnemy>() == this;

        public override void Die()
        {
            isDead = true;
        }

        public void ResetDeath()
        {
            isDead = false;
        }
    }
}
