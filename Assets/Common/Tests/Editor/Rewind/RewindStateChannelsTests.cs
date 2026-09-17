using NUnit.Framework;
using System.Reflection;
using UnityEngine;

public sealed class RewindStateChannelsTests
{
    [Test]
    public void TransformChannelRestoresLocalTransformState()
    {
        var gameObject = new GameObject("Transform Channel Test");
        try
        {
            gameObject.AddComponent<RewindEntity>();
            var channel = gameObject.AddComponent<RewindTransformStateChannel>();
            gameObject.transform.localPosition = new Vector3(3f, 4f, 5f);
            gameObject.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            gameObject.transform.localScale = new Vector3(2f, 3f, 1f);
            var writer = new RewindStateWriter();
            channel.WriteFullState(writer);

            gameObject.transform.localPosition = Vector3.zero;
            gameObject.transform.localRotation = Quaternion.identity;
            gameObject.transform.localScale = Vector3.one;
            var reader = new RewindStateReader(new System.ArraySegment<byte>(writer.Buffer, 0, writer.Length));
            channel.ApplyFullState(ref reader);

            Assert.That(gameObject.transform.localPosition, Is.EqualTo(new Vector3(3f, 4f, 5f)));
            Assert.That(gameObject.transform.localScale, Is.EqualTo(new Vector3(2f, 3f, 1f)));
            Assert.That(gameObject.transform.localRotation.eulerAngles.z, Is.EqualTo(45f).Within(0.001f));
        }
        finally
        {
            Object.DestroyImmediate(gameObject);
        }
    }

    [Test]
    public void RigidbodyChannelRestoresPhysicsStateWithoutSerializingSimulationParticipation()
    {
        var gameObject = new GameObject("Rigidbody Channel Test");
        try
        {
            gameObject.AddComponent<RewindEntity>();
            var body = gameObject.AddComponent<Rigidbody2D>();
            var channel = gameObject.AddComponent<RewindRigidbody2DStateChannel>();
            body.position = new Vector2(2f, 3f);
            body.linearVelocity = new Vector2(5f, 6f);
            body.gravityScale = 2f;
            body.constraints = RigidbodyConstraints2D.FreezeRotation;
            var writer = new RewindStateWriter();
            channel.WriteFullState(writer);

            body.position = Vector2.zero;
            body.linearVelocity = Vector2.zero;
            body.gravityScale = 0f;
            body.constraints = RigidbodyConstraints2D.None;
            var reader = new RewindStateReader(new System.ArraySegment<byte>(writer.Buffer, 0, writer.Length));
            channel.ApplyFullState(ref reader);

            Assert.That(body.position, Is.EqualTo(new Vector2(2f, 3f)));
            Assert.That(body.linearVelocity, Is.EqualTo(new Vector2(5f, 6f)));
            Assert.That(body.gravityScale, Is.EqualTo(2f));
            Assert.That(body.constraints, Is.EqualTo(RigidbodyConstraints2D.FreezeRotation));
        }
        finally
        {
            Object.DestroyImmediate(gameObject);
        }
    }

    [Test]
    public void RigidbodyChannelFreezesAtTheTimeControlBoundaryAndRestoresItsNormalParticipation()
    {
        var gameObject = new GameObject("Rigidbody Channel Time Control Test");
        try
        {
            gameObject.AddComponent<RewindEntity>();
            var body = gameObject.AddComponent<Rigidbody2D>();
            var channel = gameObject.AddComponent<RewindRigidbody2DStateChannel>();
            body.simulated = true;
            body.linearVelocity = new Vector2(3f, 4f);
            body.angularVelocity = 5f;

            channel.SetTimeControlActive(true);

            Assert.That(body.simulated, Is.False);
            Assert.That(body.linearVelocity, Is.EqualTo(Vector2.zero));
            Assert.That(body.angularVelocity, Is.EqualTo(0f));

            channel.SetTimeControlActive(false);

            Assert.That(body.simulated, Is.True);
        }
        finally
        {
            Object.DestroyImmediate(gameObject);
        }
    }

    [Test]
    public void CannonSpawnerRestoresSpawnedEnemyEntityIdsAsAuthoritativeState()
    {
        var sourceObject = new GameObject("Cannon Spawner Source State Test");
        var targetObject = new GameObject("Cannon Spawner Target State Test");
        try
        {
            sourceObject.AddComponent<RewindEntity>();
            var source = sourceObject.AddComponent<CannonSpawner>();
            GetSpawnedEnemyIds(source).Add(41);
            GetSpawnedEnemyIds(source).Add(99);

            var writer = new RewindStateWriter();
            source.WriteFullState(writer);

            targetObject.AddComponent<RewindEntity>();
            var target = targetObject.AddComponent<CannonSpawner>();
            var reader = new RewindStateReader(new System.ArraySegment<byte>(writer.Buffer, 0, writer.Length));
            target.ApplyFullState(ref reader);

            Assert.That(target.Version, Is.EqualTo(2));
            Assert.That(GetSpawnedEnemyIds(target), Is.EqualTo(new long[] { 41, 99 }));

            var beforeSpawnWriter = new RewindStateWriter();
            beforeSpawnWriter.WriteSingle(0f);
            beforeSpawnWriter.WriteBool(false);
            beforeSpawnWriter.WriteInt32(0);
            beforeSpawnWriter.WriteInt32(0);
            var beforeSpawnReader = new RewindStateReader(
                new System.ArraySegment<byte>(beforeSpawnWriter.Buffer, 0, beforeSpawnWriter.Length));
            target.ApplyFullState(ref beforeSpawnReader);

            Assert.That(GetSpawnedEnemyIds(target), Is.Empty,
                "A frame before an enemy is spawned must restore an empty cannon ownership set.");
        }
        finally
        {
            Object.DestroyImmediate(targetObject);
            Object.DestroyImmediate(sourceObject);
        }
    }

    [Test]
    public void CannonSpawnerDestroysInactiveFutureEntitiesOutsideTheRestoredOwnershipSet()
    {
        var managerObject = new GameObject("Cannon Spawner Future Cleanup Manager Test");
        var cannonObject = new GameObject("Cannon Spawner Future Cleanup Test");
        var futureEnemyObject = new GameObject("Cannon Spawner Discarded Future Enemy Test");
        try
        {
            var manager = managerObject.AddComponent<TimeRewindManager>();
            InvokeManagerAwake(manager);
            var cannonEntity = cannonObject.AddComponent<RewindEntity>();
            var cannon = cannonObject.AddComponent<CannonSpawner>();
            manager.RegisterEntity(cannonEntity);

            var futureEntity = futureEnemyObject.AddComponent<RewindEntity>();
            var factoryKey = (string)typeof(CannonSpawner)
                .GetProperty("RuntimeFactoryKey", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(cannon);
            var recipe = new RebuildRecipe(factoryKey, "PatrolEnemy", cannonEntity.EntityId, spawnSequence: 1);
            typeof(RewindEntity)
                .GetMethod("ConfigureRuntimeRebuildRecipe", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(futureEntity, new object[] { recipe });
            manager.RegisterEntity(futureEntity);
            var futureEntityId = futureEntity.EntityId;
            futureEnemyObject.SetActive(false);

            cannon.OnRewindTimeControlEnded();

            Assert.That(futureEntity == null, Is.True);
            Assert.That(manager.EntityRegistry.TryGetEntity(futureEntityId, out _), Is.False);
        }
        finally
        {
            Object.DestroyImmediate(futureEnemyObject);
            Object.DestroyImmediate(cannonObject);
            Object.DestroyImmediate(managerObject);
        }
    }

    [Test]
    public void CannonSpawnerDoesNotCountInactiveEntitiesInTheRestoredOwnershipSet()
    {
        var managerObject = new GameObject("Cannon Spawner Inactive Count Manager Test");
        var cannonObject = new GameObject("Cannon Spawner Inactive Count Test");
        var enemyObject = new GameObject("Cannon Spawner Inactive Count Enemy Test");
        try
        {
            var manager = managerObject.AddComponent<TimeRewindManager>();
            InvokeManagerAwake(manager);
            var cannonEntity = cannonObject.AddComponent<RewindEntity>();
            var cannon = cannonObject.AddComponent<CannonSpawner>();
            manager.RegisterEntity(cannonEntity);

            var enemyEntity = enemyObject.AddComponent<RewindEntity>();
            enemyObject.AddComponent<Rigidbody2D>();
            enemyObject.AddComponent<BoxCollider2D>();
            enemyObject.AddComponent<EnemyPatrol>();
            manager.RegisterEntity(enemyEntity);
            GetSpawnedEnemyIds(cannon).Add(enemyEntity.EntityId);
            enemyObject.SetActive(false);

            var count = (int)typeof(CannonSpawner)
                .GetMethod("CountActiveSpawnedEnemies", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(cannon, null);

            Assert.That(count, Is.Zero);
        }
        finally
        {
            Object.DestroyImmediate(enemyObject);
            Object.DestroyImmediate(cannonObject);
            Object.DestroyImmediate(managerObject);
        }
    }

    [Test]
    public void AnimatorChannelOnlyPausesObjectsWhoseWorldSimulationIsPaused()
    {
        var managerObject = new GameObject("Animator Channel Manager Test");
        var rewindObject = new GameObject("Rewinding Animator Test");
        var immuneObject = new GameObject("Immune Animator Test");
        try
        {
            var manager = managerObject.AddComponent<TimeRewindManager>();
            InvokeManagerAwake(manager);
            var rewindChannel = CreateAnimatorChannel(rewindObject, 0.6f);
            var immuneChannel = CreateAnimatorChannel(immuneObject, 0.8f);
            immuneObject.AddComponent<IgnoreTimeRewind>();
            manager.RegisterEntity(rewindObject.GetComponent<RewindEntity>());
            manager.RegisterEntity(immuneObject.GetComponent<RewindEntity>());

            manager.SetRewinding(true);
            InvokeAnimatorUpdate(rewindChannel);
            InvokeAnimatorUpdate(immuneChannel);

            Assert.That(rewindObject.GetComponent<Animator>().speed, Is.Zero);
            Assert.That(immuneObject.GetComponent<Animator>().speed, Is.EqualTo(0.8f));

            var writer = new RewindStateWriter();
            immuneChannel.WriteFullState(writer);
            immuneObject.GetComponent<Animator>().speed = 0f;
            var reader = new RewindStateReader(new System.ArraySegment<byte>(writer.Buffer, 0, writer.Length));
            immuneChannel.ApplyFullState(ref reader);

            Assert.That(immuneObject.GetComponent<Animator>().speed, Is.EqualTo(0.8f),
                "Applying a rewind frame must preserve an immune Animator's normal playback speed.");

            manager.SetDeathFreezeActive(true);
            InvokeAnimatorUpdate(immuneChannel);

            Assert.That(immuneObject.GetComponent<Animator>().speed, Is.Zero,
                "Death freeze intentionally pauses every object, including rewind-immune ones.");
        }
        finally
        {
            Object.DestroyImmediate(immuneObject);
            Object.DestroyImmediate(rewindObject);
            Object.DestroyImmediate(managerObject);
        }
    }

    private static RewindAnimatorStateChannel CreateAnimatorChannel(GameObject gameObject, float speed)
    {
        gameObject.AddComponent<RewindEntity>();
        var animator = gameObject.AddComponent<Animator>();
        animator.speed = speed;
        var channel = gameObject.AddComponent<RewindAnimatorStateChannel>();
        typeof(RewindAnimatorStateChannel)
            .GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(channel, null);
        return channel;
    }

    private static void InvokeAnimatorUpdate(RewindAnimatorStateChannel channel)
    {
        typeof(RewindAnimatorStateChannel)
            .GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(channel, null);
    }

    private static System.Collections.Generic.List<long> GetSpawnedEnemyIds(CannonSpawner cannon)
    {
        return (System.Collections.Generic.List<long>)typeof(CannonSpawner)
            .GetField("spawnedEnemyEntityIds", BindingFlags.Instance | BindingFlags.NonPublic)
            .GetValue(cannon);
    }

    private static void InvokeManagerAwake(TimeRewindManager manager)
    {
        typeof(TimeRewindManager)
            .GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(manager, null);
    }
}
