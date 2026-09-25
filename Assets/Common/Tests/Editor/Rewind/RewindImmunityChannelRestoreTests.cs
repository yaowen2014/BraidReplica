using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Restoring a recorded frame must not write channel state onto a rewind-immune
/// object. The player standing on a RewindImmunitySupportSurface is the live case:
/// its frames are captured normally, but the restore path has to skip it (#215).
/// </summary>
[TestFixture]
public sealed class RewindImmunityChannelRestoreTests
{
    private static readonly FieldInfo ImmunityField = typeof(PlayerController).GetField(
        "isStandingOnRewindImmunitySupportSurface",
        BindingFlags.Instance | BindingFlags.NonPublic);

    private static readonly FieldInfo ManagerPlayerField = typeof(TimeRewindManager).GetField(
        "player",
        BindingFlags.Instance | BindingFlags.NonPublic);

    private static readonly FieldInfo PlayerBodyField = typeof(PlayerController).GetField(
        "body",
        BindingFlags.Instance | BindingFlags.NonPublic);

    private static readonly FieldInfo PlayerBodyColliderField = typeof(PlayerController).GetField(
        "bodyCollider",
        BindingFlags.Instance | BindingFlags.NonPublic);

    private static readonly FieldInfo ManagerIsRewindingField = typeof(TimeRewindManager).GetField(
        "isRewinding",
        BindingFlags.Instance | BindingFlags.NonPublic);

    private static readonly FieldInfo ActiveSurfacesField = typeof(RewindImmunitySupportSurface).GetField(
        "ActiveInstances",
        BindingFlags.Static | BindingFlags.NonPublic);

    private static readonly MethodInfo CacheSurfaceCollidersMethod = typeof(RewindImmunitySupportSurface).GetMethod(
        "CacheSurfaceColliders",
        BindingFlags.Instance | BindingFlags.NonPublic);

    [Test]
    public void ImmunePlayerKeepsLiveStateWhenFrameworkChannelsRestore()
    {
        var managerObject = new GameObject("Rewind Immunity Manager Test");
        var playerObject = new GameObject("Rewind Immunity Player Test");
        try
        {
            var manager = managerObject.AddComponent<TimeRewindManager>();
            var body = playerObject.AddComponent<Rigidbody2D>();
            playerObject.AddComponent<BoxCollider2D>();
            // PlayerController 的 [RequireComponent] 里写的是抽象类型 Collider2D，
            // 必须先手动挂上具体碰撞体，AddComponent<PlayerController>() 才会成功。
            var player = playerObject.AddComponent<PlayerController>();
            Assert.That(player, Is.Not.Null, "PlayerController 未成功挂载");

            // Awake/OnEnable do not run for edit-mode tests, so the framework
            // channels that PlayerController normally bootstraps are added here.
            var entity = playerObject.GetComponent<RewindEntity>();
            if (entity == null)
            {
                entity = playerObject.AddComponent<RewindEntity>();
            }

            if (playerObject.GetComponent<RewindRigidbody2DStateChannel>() == null)
            {
                playerObject.AddComponent<RewindRigidbody2DStateChannel>();
            }

            manager.RegisterEntity(entity);
            ManagerPlayerField.SetValue(manager, player);

            body.position = new Vector2(1f, 2f);
            CaptureGlobalFrame(manager, 10);

            SetImmunity(player, true);
            body.position = new Vector2(5f, 6f);

            RestoreGlobalFrameworkChannels(manager, 10);
            Assert.That(
                body.position,
                Is.EqualTo(new Vector2(5f, 6f)),
                "免疫实体在回溯恢复时不应被写回历史状态");

            SetImmunity(player, false);
            RestoreGlobalFrameworkChannels(manager, 10);
            Assert.That(
                body.position,
                Is.EqualTo(new Vector2(1f, 2f)),
                "取消免疫后同一帧恢复应写回历史状态");
        }
        finally
        {
            Object.DestroyImmediate(playerObject);
            Object.DestroyImmediate(managerObject);
        }
    }

    [Test]
    public void EntityThatBecomesIgnoreTimeRewindAfterCaptureIsNotRestored()
    {
        var managerObject = new GameObject("Late Immunity Manager Test");
        var entityObject = new GameObject("Late Immunity Entity Test");
        try
        {
            var manager = managerObject.AddComponent<TimeRewindManager>();
            var entity = entityObject.AddComponent<RewindEntity>();
            var body = entityObject.AddComponent<Rigidbody2D>();
            entityObject.AddComponent<RewindRigidbody2DStateChannel>();
            manager.RegisterEntity(entity);

            body.position = new Vector2(1f, 1f);
            CaptureGlobalFrame(manager, 20);

            // 运行期才获得常驻免疫（例如生成逻辑补上标记）时，历史里已经留下了它的记录，
            // 恢复侧必须靠免疫判断跳过，而不能只依赖采集侧的排除。
            entityObject.AddComponent<IgnoreTimeRewind>();
            body.position = new Vector2(4f, 4f);

            RestoreGlobalFrameworkChannels(manager, 20);
            Assert.That(
                body.position,
                Is.EqualTo(new Vector2(4f, 4f)),
                "常驻免疫实体不应被写回历史状态");
        }
        finally
        {
            Object.DestroyImmediate(entityObject);
            Object.DestroyImmediate(managerObject);
        }
    }

    private static void SetImmunity(PlayerController player, bool value)
    {
        Assert.That(ImmunityField, Is.Not.Null, "PlayerController 的免疫标志字段名发生变化");
        ImmunityField.SetValue(player, value);
    }

    /// <summary>
    /// #247 的移动平台场景：回溯期间被回溯的支撑平台 Rigidbody2D 处于 simulated = false，
    /// 物理查询看不到它的碰撞体（Play 模式的 KC044 探针已实测 OverlapBox 命中为 0），因此需要
    /// 一条不依赖物理查询的包围盒兜底判定。EditMode 下运行时创建的组件不会触发 Awake/OnEnable，
    /// 所以这里直接注入实例表并刷新碰撞体缓存（Play 模式下这两步由组件自身完成）。
    /// </summary>
    [Test]
    public void BoundsFallbackFindsSupportSurfaceWithoutPhysicsQueries()
    {
        var surfaceObject = new GameObject("Rewind Immunity Bounds Surface Test");
        var playerObject = new GameObject("Rewind Immunity Bounds Player Test");
        try
        {
            surfaceObject.transform.position = new Vector3(0f, -0.5f, 0f);
            var surfaceCollider = surfaceObject.AddComponent<BoxCollider2D>();
            surfaceCollider.size = new Vector2(4f, 1f);
            var surface = surfaceObject.AddComponent<RewindImmunitySupportSurface>();

            var playerCollider = playerObject.AddComponent<BoxCollider2D>();
            playerCollider.size = new Vector2(0.6f, 1f);
            var player = playerObject.AddComponent<PlayerController>();
            Assert.That(player, Is.Not.Null, "PlayerController 未成功挂载");
            Assert.That(PlayerBodyColliderField, Is.Not.Null, "PlayerController.bodyCollider 字段名发生变化");
            PlayerBodyColliderField.SetValue(player, playerCollider);

            Assert.That(ActiveSurfacesField, Is.Not.Null, "RewindImmunitySupportSurface.ActiveInstances 字段名发生变化");
            var activeSurfaces = ActiveSurfacesField.GetValue(null) as List<RewindImmunitySupportSurface>;
            Assert.That(activeSurfaces, Is.Not.Null);
            Assert.That(CacheSurfaceCollidersMethod, Is.Not.Null, "CacheSurfaceColliders 方法名发生变化");
            CacheSurfaceCollidersMethod.Invoke(surface, null);
            activeSurfaces.Add(surface);
            try
            {
                // 脚底停在表面顶面之上：兜底判定应命中。
                playerObject.transform.position = new Vector3(0f, 0.52f, 0f);
                Physics2D.SyncTransforms();
                Assert.That(
                    FindBoundsSupport(player),
                    Is.EqualTo(surfaceObject),
                    "包围盒兜底判定应命中脚下的免疫表面");

                // 离开表面的水平范围：不应命中。
                playerObject.transform.position = new Vector3(-3f, 0.52f, 0f);
                Physics2D.SyncTransforms();
                Assert.That(
                    FindBoundsSupport(player),
                    Is.Null,
                    "离开表面水平范围后不应命中");

                // 明显高于表面：不应命中。
                playerObject.transform.position = new Vector3(0f, 3f, 0f);
                Physics2D.SyncTransforms();
                Assert.That(
                    FindBoundsSupport(player),
                    Is.Null,
                    "悬空高于表面时不应命中");
            }
            finally
            {
                activeSurfaces.Remove(surface);
            }
        }
        finally
        {
            Object.DestroyImmediate(playerObject);
            Object.DestroyImmediate(surfaceObject);
        }
    }

    private static GameObject FindBoundsSupport(PlayerController player)
    {
        var method = typeof(PlayerController).GetMethod(
            "TryFindRewindImmunitySupportSurfaceBelowIgnoringPhysics",
            BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(method, Is.Not.Null, "PlayerController 的包围盒兜底搜索方法名发生变化");
        var arguments = new object[] { null, null };
        var found = (bool)method.Invoke(player, arguments);
        var surface = found ? arguments[0] as RewindImmunitySupportSurface : null;
        return surface != null ? surface.gameObject : null;
    }

    /// <summary>
    /// #247：玩家曾经站在 RewindImmunitySupportSurface 顶部（历史帧里免疫），离开表面后再回溯，
    /// 跨过"当时站在表面上"的帧时必须重新获得免疫，并且不再被继续写回更早的历史位置。
    /// </summary>
    [Test]
    public void ImmunityIsRegainedWhenRewindCrossesHistoricalImmuneFrames()
    {
        var managerObject = new GameObject("Rewind Immunity Regain Manager Test");
        var surfaceObject = new GameObject("Rewind Immunity Regain Surface Test");
        var playerObject = new GameObject("Rewind Immunity Regain Player Test");
        try
        {
            var manager = managerObject.AddComponent<TimeRewindManager>();

            // 受保护表面：4x1 的盒子放在 y=-0.5，顶面正好在 y=0。
            surfaceObject.transform.position = new Vector3(0f, -0.5f, 0f);
            var surfaceCollider = surfaceObject.AddComponent<BoxCollider2D>();
            surfaceCollider.size = new Vector2(4f, 1f);
            surfaceObject.AddComponent<RewindImmunitySupportSurface>();
            surfaceObject.SetActive(false);
            surfaceObject.SetActive(true);

            var body = playerObject.AddComponent<Rigidbody2D>();
            var playerCollider = playerObject.AddComponent<BoxCollider2D>();
            playerCollider.size = new Vector2(0.6f, 1f);
            var player = playerObject.AddComponent<PlayerController>();
            Assert.That(player, Is.Not.Null, "PlayerController 未成功挂载");

            var entity = playerObject.GetComponent<RewindEntity>();
            if (entity == null)
            {
                entity = playerObject.AddComponent<RewindEntity>();
            }

            if (playerObject.GetComponent<RewindRigidbody2DStateChannel>() == null)
            {
                playerObject.AddComponent<RewindRigidbody2DStateChannel>();
            }

            Assert.That(PlayerBodyField, Is.Not.Null, "PlayerController.body 字段名发生变化");
            Assert.That(PlayerBodyColliderField, Is.Not.Null, "PlayerController.bodyCollider 字段名发生变化");
            PlayerBodyField.SetValue(player, body);
            PlayerBodyColliderField.SetValue(player, playerCollider);

            manager.RegisterEntity(entity);
            ManagerPlayerField.SetValue(manager, player);

            // 先采集"离开表面"的一帧：x=-3 与表面 [-2,2] 无重叠。
            body.position = new Vector2(-3f, 0.52f);
            Physics2D.SyncTransforms();
            player.RefreshRewindImmunitySupportSurface();
            Assert.That(
                player.IsStandingOnRewindImmunitySupportSurface,
                Is.False,
                "前置条件：不在表面上时不应免疫");
            CaptureGlobalFrame(manager, 30);

            // 再采集"站在表面上"的一帧。
            body.position = new Vector2(0f, 0.52f);
            Physics2D.SyncTransforms();
            player.RefreshRewindImmunitySupportSurface();
            Assert.That(
                player.IsStandingOnRewindImmunitySupportSurface,
                Is.True,
                "前置条件：站在表面上时应获得免疫");
            CaptureGlobalFrame(manager, 31);

            // 离开表面并进入回溯（播放外的测试不会自己跑 FixedUpdate，这里显式置位）。
            body.position = new Vector2(-3f, 0.52f);
            Physics2D.SyncTransforms();
            player.RefreshRewindImmunitySupportSurface();
            Assert.That(
                player.IsStandingOnRewindImmunitySupportSurface,
                Is.False,
                "前置条件：离开表面后免疫应解除");
            Assert.That(ManagerIsRewindingField, Is.Not.Null, "TimeRewindManager.isRewinding 字段名发生变化");
            ManagerIsRewindingField.SetValue(manager, true);

            // 回溯到"当时站在表面上"的帧：该帧会被写回（判定时尚未免疫），写回后必须重新获得免疫。
            RestoreGlobalFrameworkChannels(manager, 31);
            Assert.That(
                body.position.x,
                Is.EqualTo(0f).Within(0.01f),
                "回溯进入历史免疫帧时，玩家位置应先被写回平台上");
            Assert.That(
                player.IsStandingOnRewindImmunitySupportSurface,
                Is.True,
                "回溯跨过历史免疫帧后必须重新获得免疫（#247）");

            // 再回溯更早一帧：免疫已重新生效，玩家不应再被写回。
            RestoreGlobalFrameworkChannels(manager, 30);
            Assert.That(
                body.position.x,
                Is.EqualTo(0f).Within(0.01f),
                "重新获得免疫后不应再被写回到更早的历史位置");
        }
        finally
        {
            Object.DestroyImmediate(playerObject);
            Object.DestroyImmediate(surfaceObject);
            Object.DestroyImmediate(managerObject);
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

    private static void RestoreGlobalFrameworkChannels(TimeRewindManager manager, long frameId)
    {
        var method = typeof(TimeRewindManager).GetMethod(
            "RestoreGlobalFrameworkChannels",
            BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(method, Is.Not.Null);
        method.Invoke(manager, new object[] { frameId });
    }
}
