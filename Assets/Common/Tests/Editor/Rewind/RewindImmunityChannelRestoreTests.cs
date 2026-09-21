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
