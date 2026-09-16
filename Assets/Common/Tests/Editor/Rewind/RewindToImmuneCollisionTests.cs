using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

[TestFixture]
public sealed class RewindToImmuneCollisionTests
{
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
