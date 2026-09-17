using System.Collections.Generic;
using System.Collections;
using System;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Play Mode probe for recording and comparing the manager's resolved world frame.</summary>
[DisallowMultipleComponent]
public sealed class KC062GlobalFrameDiagnostics : MonoBehaviour
{
    [SerializeField] private TimeRewindManager manager;

    private readonly Dictionary<long, bool> recordedExistence = new();
    private readonly Dictionary<long, string> recordedFrameStates = new();
    private long recordedFrameId = -1;
    private long futureFrameId = -1;
    private long postBaselineProjectileEntityId;
    private GameObject postBaselineImmuneCloud;
    private long selectedHistoryEntityId;
    private Vector2 historyEntityListScroll;
    private readonly List<Vector3> selectedHistoryTrace = new();
    private long traceFrameId = long.MinValue;
    private long traceEntityId;
    private string lastExportHint;
    private Coroutine automatedScenario;
    private Coroutine branchVerification;

    public string Summary { get; private set; } = "F6 records; F8 restores; F7 compares; F9 branches; F10 runs the complete probe.";

    private void Awake() => manager ??= FindFirstObjectByType<TimeRewindManager>();

    private void Update()
    {
        var keyboard = Keyboard.current;
        if (keyboard == null) return;
        if (keyboard.f6Key.wasPressedThisFrame) RecordCurrentFrame();
        if (keyboard.f8Key.wasPressedThisFrame) RestoreRecordedFrame();
        if (keyboard.f7Key.wasPressedThisFrame) CompareCurrentFrame();
        if (keyboard.f9Key.wasPressedThisFrame) ResumeAndCheckBranchTruncation();
        if (keyboard.f10Key.wasPressedThisFrame && automatedScenario == null) automatedScenario = StartCoroutine(RunAutomatedScenario());
        if (keyboard.f12Key.wasPressedThisFrame) ExportFrames(keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed);
    }

    private void ExportFrames(bool exportAllRetainedFrames)
    {
        var result = exportAllRetainedFrames
            ? TimeRewindFrameExport.ExportAllRetainedFrames(manager)
            : TimeRewindFrameExport.ExportRecentFrames(manager);
        if (!result.Succeeded)
        {
            Summary = $"FAIL: frame export failed: {result.Error}";
            lastExportHint = Summary;
            Debug.LogError(lastExportHint, this);
            return;
        }

        var range = result.FrameIds.Count > 0
            ? $"{result.FrameIds[0]}-{result.FrameIds[result.FrameIds.Count - 1]}"
            : "empty";
        lastExportHint = $"Exported {result.FrameIds.Count} frame(s) ({range}): {result.FilePath}";
        Summary = lastExportHint;
        Debug.Log(lastExportHint, this);
    }

    public void RecordCurrentFrame()
    {
        if (!TryInspectCurrentFrame(out var inspection)) return;
        recordedExistence.Clear();
        recordedFrameStates.Clear();
        for (var i = 0; i < inspection.Entities.Count; i++)
        {
            var entity = inspection.Entities[i];
            recordedExistence[entity.EntityId] = entity.IsExist;
            recordedFrameStates[entity.EntityId] = BuildStoredStateSignature(entity);
        }
        recordedFrameId = inspection.FrameId;
        futureFrameId = manager.NextTimelineFrameId - 1;
        Summary = $"Recorded frame {recordedFrameId}: {recordedExistence.Count} lifecycle records and resolved channels.";
    }

    public void CompareCurrentFrame()
    {
        if (recordedFrameId < 0) { Summary = "FAIL: record a frame first with F6."; return; }
        if (!TryInspectCurrentFrame(out var inspection)) return;
        var mismatches = inspection.FrameId == recordedFrameId ? 0 : 1;
        var inspectedStates = new Dictionary<long, string>();
        for (var i = 0; i < inspection.Entities.Count; i++)
        {
            var entity = inspection.Entities[i];
            inspectedStates[entity.EntityId] = BuildStoredStateSignature(entity);
        }

        foreach (var pair in recordedFrameStates)
        {
            if (!inspectedStates.TryGetValue(pair.Key, out var actual) || !string.Equals(pair.Value, actual, StringComparison.Ordinal))
            {
                mismatches++;
            }
        }

        foreach (var pair in recordedExistence)
        {
            var isLive = manager.EntityRegistry.TryGetEntity(pair.Key, out var entity) && entity.gameObject.activeSelf;
            if (pair.Value != isLive) mismatches++;
        }

        Summary = mismatches == 0
            ? $"PASS: restored lifecycle and resolved global channels match frame {recordedFrameId}."
            : $"FAIL: {mismatches} restored lifecycle/channel mismatches against frame {recordedFrameId}.";
    }

    public void RestoreRecordedFrame()
    {
        if (recordedFrameId < 0) { Summary = "FAIL: record a frame first with F6."; return; }
        futureFrameId = manager != null ? manager.NextTimelineFrameId - 1 : -1;
        if (manager == null || !manager.TryRestoreGlobalFrame(recordedFrameId))
        {
            Summary = $"FAIL: could not directly restore frame {recordedFrameId}.";
            return;
        }
        Summary = $"Directly restored frame {recordedFrameId}; press F7 to compare.";
    }

    public void ResumeAndCheckBranchTruncation()
    {
        if (recordedFrameId < 0 || futureFrameId <= recordedFrameId)
        {
            Summary = "FAIL: record an earlier frame while later frames exist before pressing F9.";
            return;
        }
        manager.SetRewinding(false);
        Summary = $"Resuming from {recordedFrameId}; waiting to verify discarded future frame {futureFrameId}.";
        branchVerification = StartCoroutine(VerifyBranchTruncation());
    }

    private IEnumerator VerifyBranchTruncation()
    {
        yield return WaitForBranchedCapture();
        var discarded = !manager.TryInspectGlobalFrame(futureFrameId, out _);
        Summary = discarded
            ? $"PASS: future frame {futureFrameId} was discarded after branching from {recordedFrameId}."
            : $"FAIL: future frame {futureFrameId} is still retained after branch capture.";
        branchVerification = null;
    }

    private IEnumerator RunAutomatedScenario()
    {
        manager.SetDeathFreezeActive(false);
        if (!TryValidateStationCoverage())
        {
            automatedScenario = null;
            yield break;
        }

        // Let Awake/OnEnable registration settle so the recorded baseline is a
        // real centralized frame, rather than a scene-load partial frame.
        yield return new WaitForFixedUpdate();
        RecordCurrentFrame();
        if (recordedFrameId < 0)
        {
            automatedScenario = null;
            yield break;
        }

        yield return RunStationStateTransitions();
        if (Summary.StartsWith("FAIL", StringComparison.Ordinal))
        {
            automatedScenario = null;
            yield break;
        }

        yield return WaitForLifecycleAndImmunityTransitions();
        if (Summary.StartsWith("FAIL", StringComparison.Ordinal))
        {
            automatedScenario = null;
            yield break;
        }

        futureFrameId = manager.NextTimelineFrameId - 1;
        if (!manager.TryRestoreGlobalFrame(recordedFrameId))
        {
            Summary = $"FAIL: automated direct restore of frame {recordedFrameId} failed.";
            automatedScenario = null;
            yield break;
        }

        if (!WasPostBaselineProjectileRemoved() || postBaselineImmuneCloud == null ||
            !postBaselineImmuneCloud.activeInHierarchy ||
            postBaselineImmuneCloud.GetComponent<IgnoreTimeRewind>() == null)
        {
            Summary = "FAIL: KC062 restore did not preserve immune output and remove post-baseline rewindable output.";
            automatedScenario = null;
            yield break;
        }

        CompareCurrentFrame();
        if (!Summary.StartsWith("PASS"))
        {
            automatedScenario = null;
            yield break;
        }

        manager.SetRewinding(false);
        yield return VerifyKeyCanBeCollectedAgainAfterRestore();
        if (Summary.StartsWith("FAIL", StringComparison.Ordinal))
        {
            automatedScenario = null;
            yield break;
        }

        yield return WaitForBranchedCapture();
        var discarded = !manager.TryInspectGlobalFrame(futureFrameId, out _);
        Summary = discarded
            ? $"PASS: relations, post-restore key re-pickup, lifecycle generation, immunity inheritance, direct restore, and branch truncation succeeded at frame {recordedFrameId}."
            : $"FAIL: automated branch retained future frame {futureFrameId}.";
        automatedScenario = null;
    }

    private IEnumerator RunStationStateTransitions()
    {
        var player = FindStation<PlayerController>("Player_RelationStation");
        var key = FindStation<KeyPickup>("Key_Relation");
        var keyDoor = FindStation<KeyDoor>("KeyDoor_Relation");
        var lever = FindStation<LeverSwitch2D>("Lever_Relation");
        var platform = FindStation<SolidMovingPlatform>("MovingPlatform_Relation");
        var enemy = FindStation<EnemyPatrol>("Enemy_KeyRelation");
        var clearDoor = FindStation<EnemyClearUnlockDoor>("EnemyClearDoor_Relation");
        var playerKeyState = player != null ? player.GetComponent<PlayerKeyState>() : null;
        if (player == null || key == null || keyDoor == null || lever == null || platform == null ||
            enemy == null || clearDoor == null || playerKeyState == null)
        {
            Summary = "FAIL: KC062 relation station references could not be resolved.";
            yield break;
        }

        if (player.IsDead || key.IsCollected || playerKeyState.HasKey || keyDoor.IsOpen || clearDoor.IsUnlocked)
        {
            Summary = "FAIL: KC062 relation station did not begin from its required closed state.";
            yield break;
        }

        // These are actual gameplay paths: move the physical player through the
        // pickup and door, then interact with the lever only after its trigger
        // has registered the same player.
        TeleportPlayer(player, key.transform.position);
        yield return new WaitForFixedUpdate();
        yield return new WaitForFixedUpdate();
        if (!key.IsCollected || !playerKeyState.HasKey)
        {
            Summary = "FAIL: player did not collect the KC062 rewindable key.";
            yield break;
        }

        TeleportPlayer(player, keyDoor.transform.position);
        yield return new WaitForFixedUpdate();
        yield return new WaitForFixedUpdate();
        if (!keyDoor.IsOpen || playerKeyState.HasKey)
        {
            Summary = "FAIL: player did not consume the KC062 key at its door.";
            yield break;
        }

        var previousLeverDirection = lever.CurrentDirection;
        var previousPlatformDirection = platform.CurrentDirection;
        TeleportPlayer(player, lever.transform.position);
        yield return new WaitForFixedUpdate();
        if (!lever.TryInteract(player) || lever.CurrentDirection == previousLeverDirection ||
            platform.CurrentDirection == previousPlatformDirection)
        {
            Summary = "FAIL: KC062 lever did not reverse its bound moving platform.";
            yield break;
        }

        enemy.Die();
        yield return new WaitForFixedUpdate();
        if (!enemy.IsDead || !clearDoor.IsUnlocked)
        {
            Summary = "FAIL: KC062 enemy-clear door did not unlock after its tracked enemy died.";
        }
    }

    private IEnumerator VerifyKeyCanBeCollectedAgainAfterRestore()
    {
        var player = FindStation<PlayerController>("Player_RelationStation");
        var key = FindStation<KeyPickup>("Key_Relation");
        var playerKeyState = player != null ? player.GetComponent<PlayerKeyState>() : null;
        var playerCollider = player != null ? player.GetComponent<Collider2D>() : null;
        var keyBodyCollider = FindKeyCollider(key, isTrigger: false);
        var keyPickupTrigger = FindKeyCollider(key, isTrigger: true);
        yield return new WaitForFixedUpdate();
        if (player == null || key == null || playerKeyState == null || playerCollider == null ||
            keyBodyCollider == null || keyPickupTrigger == null || key.IsCollected || playerKeyState.HasKey)
        {
            Summary = "FAIL: KC062 key was not restored to its uncollected baseline state.";
            yield break;
        }

        var playerLayer = LayerMask.NameToLayer("Player");
        var enemyLayer = LayerMask.NameToLayer("Enemy");
        var itemsLayer = LayerMask.NameToLayer("Items");
        var dynamicEntityMask = (1 << playerLayer) | (1 << enemyLayer);
        if (keyBodyCollider.gameObject.layer != itemsLayer ||
            (keyBodyCollider.excludeLayers.value & dynamicEntityMask) != dynamicEntityMask ||
            (keyPickupTrigger.excludeLayers.value & dynamicEntityMask) != 0 ||
            Physics2D.GetIgnoreCollision(keyBodyCollider, playerCollider) ||
            Physics2D.GetIgnoreCollision(keyPickupTrigger, playerCollider))
        {
            Summary = "FAIL: KC062 restore did not rebuild the key layer and Collider Override contract.";
            yield break;
        }

        TeleportPlayer(player, key.transform.position);
        yield return new WaitForFixedUpdate();
        yield return new WaitForFixedUpdate();
        if (!key.IsCollected || !playerKeyState.HasKey)
        {
            Summary = "FAIL: player could not collect the key again after restoring its pre-pickup frame.";
        }
    }

    private static Collider2D FindKeyCollider(KeyPickup key, bool isTrigger)
    {
        if (key == null)
        {
            return null;
        }

        var colliders = key.GetComponents<Collider2D>();
        for (var i = 0; i < colliders.Length; i++)
        {
            if (colliders[i].isTrigger == isTrigger)
            {
                return colliders[i];
            }
        }

        return null;
    }

    private IEnumerator WaitForLifecycleAndImmunityTransitions()
    {
        var projectileCannon = FindStation<ProjectileCannonSpawner>("Lifecycle_ProjectileCannon");
        var cloudCannon = FindStation<CloudPlatformCannonSpawner>("Lifecycle_CloudPlatformCannon");
        if (projectileCannon == null || cloudCannon == null || cloudCannon.GetComponent<IgnoreTimeRewind>() == null)
        {
            Summary = "FAIL: KC062 lifecycle cannon stations are not configured for rewind and immunity coverage.";
            yield break;
        }

        var baselineProjectileCount = projectileCannon.LogicalProjectileCount;
        var baselineImmuneCloudCount = CountRuntimeCloudPlatformsWithImmunity();
        var baselineProjectileEntityIds = CollectRuntimeEntityIds<CannonProjectile>();
        var baselineImmuneCloudEntityIds = CollectRuntimeEntityIds<CloudPlatform>(requireImmunity: true);
        for (var frame = 0; frame < 160; frame++)
        {
            yield return new WaitForFixedUpdate();
            if (projectileCannon.LogicalProjectileCount <= baselineProjectileCount ||
                CountRuntimeCloudPlatformsWithImmunity() <= baselineImmuneCloudCount)
            {
                continue;
            }

            var projectile = FindNewestRuntimeProjectile(baselineProjectileEntityIds);
            var projectileEntity = projectile != null ? projectile.GetComponent<RewindEntity>() : null;
            postBaselineImmuneCloud = FindNewestRuntimeImmuneCloudPlatform(baselineImmuneCloudEntityIds);
            if (projectileEntity == null || !projectileEntity.IsBound || postBaselineImmuneCloud == null)
            {
                Summary = "FAIL: KC062 spawned outputs were missing centralized identities or inherited immunity.";
                yield break;
            }

            postBaselineProjectileEntityId = projectileEntity.EntityId;
            yield break;
        }

        Summary = "FAIL: KC062 cannons did not produce both rewindable and immune outputs in the fixed-frame window.";
    }

    private bool WasPostBaselineProjectileRemoved()
    {
        if (postBaselineProjectileEntityId <= 0)
        {
            return false;
        }

        return !manager.EntityRegistry.TryGetEntity(postBaselineProjectileEntityId, out var entity) ||
               entity == null || !entity.gameObject.activeInHierarchy;
    }

    private static int CountRuntimeCloudPlatformsWithImmunity()
    {
        var count = 0;
        var platforms = FindObjectsByType<CloudPlatform>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (var i = 0; i < platforms.Length; i++)
        {
            var entity = platforms[i].GetComponent<RewindEntity>();
            if (entity != null && !entity.IsSceneBound && platforms[i].GetComponent<IgnoreTimeRewind>() != null)
            {
                count++;
            }
        }

        return count;
    }

    private static HashSet<long> CollectRuntimeEntityIds<T>(bool requireImmunity = false) where T : Component
    {
        var entityIds = new HashSet<long>();
        var components = FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (var i = 0; i < components.Length; i++)
        {
            var entity = components[i].GetComponent<RewindEntity>();
            if (entity != null && !entity.IsSceneBound && entity.IsBound &&
                (!requireImmunity || components[i].GetComponent<IgnoreTimeRewind>() != null))
            {
                entityIds.Add(entity.EntityId);
            }
        }

        return entityIds;
    }

    private static GameObject FindNewestRuntimeImmuneCloudPlatform(HashSet<long> baselineEntityIds)
    {
        var platforms = FindObjectsByType<CloudPlatform>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        CloudPlatform newest = null;
        var newestSequence = int.MinValue;
        for (var i = platforms.Length - 1; i >= 0; i--)
        {
            var entity = platforms[i].GetComponent<RewindEntity>();
            if (entity != null && !entity.IsSceneBound && entity.IsBound &&
                !baselineEntityIds.Contains(entity.EntityId) &&
                platforms[i].GetComponent<IgnoreTimeRewind>() != null &&
                entity.RebuildRecipe.SpawnSequence > newestSequence)
            {
                newest = platforms[i];
                newestSequence = entity.RebuildRecipe.SpawnSequence;
            }
        }

        return newest != null ? newest.gameObject : null;
    }

    private static CannonProjectile FindNewestRuntimeProjectile(HashSet<long> baselineEntityIds)
    {
        var projectiles = FindObjectsByType<CannonProjectile>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        CannonProjectile newest = null;
        var newestSequence = int.MinValue;
        for (var i = projectiles.Length - 1; i >= 0; i--)
        {
            var entity = projectiles[i].GetComponent<RewindEntity>();
            if (entity != null && !entity.IsSceneBound && entity.IsBound &&
                !baselineEntityIds.Contains(entity.EntityId) &&
                projectiles[i].GetComponent<IgnoreTimeRewind>() == null &&
                entity.RebuildRecipe.SpawnSequence > newestSequence)
            {
                newest = projectiles[i];
                newestSequence = entity.RebuildRecipe.SpawnSequence;
            }
        }

        return newest;
    }

    private static T FindStation<T>(string objectName) where T : Component
    {
        var station = GameObject.Find(objectName);
        return station != null ? station.GetComponent<T>() : null;
    }

    private static void TeleportPlayer(PlayerController player, Vector3 worldPosition)
    {
        player.transform.SetPositionAndRotation(worldPosition, Quaternion.identity);
        var body = player.GetComponent<Rigidbody2D>();
        if (body != null)
        {
            body.position = worldPosition;
            body.linearVelocity = Vector2.zero;
            body.angularVelocity = 0f;
        }
    }

    private bool TryValidateStationCoverage()
    {
        var missing = new List<string>();
        RequireStation<PlayerController>("Player", missing);
        RequireStation<EnemyPatrol>("PatrolEnemy", missing);
        RequireStation<AmbushRabbitEnemy>("AmbushRabbit", missing);
        RequireStation<PipePlantEnemy>("PipePlant", missing);
        RequireStation<KeyPickup>("KeyPickup", missing);
        RequireStation<KeyDoor>("KeyDoor", missing);
        RequireStation<EnemyClearUnlockDoor>("EnemyClearDoor", missing);
        RequireStation<LeverSwitch2D>("Lever", missing);
        RequireStation<SolidMovingPlatform>("MovingPlatform", missing);
        RequireStation<CloudPlatform>("CloudPlatform", missing);
        RequireStation<ProjectileCannonSpawner>("ProjectileCannon", missing);
        RequireStation<CloudPlatformCannonSpawner>("CloudPlatformCannon", missing);
        RequireStation<ParallaxLayer>("Parallax", missing);
        RequireStation<BackgroundMusicRewindPlayer>("BackgroundMusic", missing);
        RequireStation<IgnoreTimeRewind>("IgnoreTimeRewind", missing);

        if (missing.Count == 0)
        {
            return true;
        }

        Summary = $"FAIL: KC062 station coverage is missing {string.Join(", ", missing)}.";
        return false;
    }

    private static void RequireStation<T>(string name, List<string> missing) where T : Component
    {
        if (FindFirstObjectByType<T>() == null)
        {
            missing.Add(name);
        }
    }

    private IEnumerator WaitForBranchedCapture()
    {
        // A coroutine resumed from WaitForFixedUpdate can run before another
        // script's subsequent FixedUpdate. Wait until the manager has captured
        // a new branch frame rather than assuming a single fixed yield is enough.
        for (var attempt = 0; attempt < 5; attempt++)
        {
            yield return new WaitForFixedUpdate();
            if (manager != null && manager.CurrentTimelineFrameId != recordedFrameId)
            {
                yield break;
            }
        }
    }

    private bool TryInspectCurrentFrame(out RewindFrameInspection inspection)
    {
        inspection = null;
        if (manager == null || manager.CurrentTimelineFrameId < 0 || !manager.TryInspectGlobalFrame(manager.CurrentTimelineFrameId, out inspection))
        {
            Summary = "No captured global frame is available yet.";
            return false;
        }
        return true;
    }

    private static string BuildStoredStateSignature(RewindEntityFrameInspection entity)
    {
        return entity.IsExist ? BuildChannelSignature(entity.ResolvedChannels) : "absent";
    }

    private static string BuildChannelSignature(IReadOnlyList<RewindChannelState> channels)
    {
        var ordered = new List<RewindChannelState>(channels);
        ordered.Sort((left, right) => string.CompareOrdinal(left.ChannelId, right.ChannelId));
        var builder = new StringBuilder();
        for (var i = 0; i < ordered.Count; i++)
        {
            var channel = ordered[i];
            builder.Append(channel.ChannelId).Append('|').Append(channel.Version).Append('|')
                .Append(Convert.ToBase64String(channel.Payload)).Append(';');
        }

        return builder.ToString();
    }

    private void OnGUI()
    {
        const float panelX = 16f;
        const float panelY = 16f;
        const float panelWidth = 920f;
        const float panelHeight = 280f;
        GUI.Box(new Rect(panelX, panelY, panelWidth, panelHeight), "KC062 Global Frame Diagnostics (read-only)");
        GUI.Label(new Rect(30f, 40f, 890f, 22f), Summary);
        GUI.Label(new Rect(30f, 62f, 890f, 18f), string.IsNullOrEmpty(lastExportHint) ? "F12: export recent 120 frames; Shift+F12: export all retained frames." : lastExportHint);

        if (manager == null || manager.CurrentTimelineFrameId < 0 ||
            !manager.TryInspectGlobalFrame(manager.CurrentTimelineFrameId, out var inspection))
        {
            GUI.Label(new Rect(30f, 84f, 890f, 22f), "Waiting for a captured global frame.");
            return;
        }

        GUI.Label(
            new Rect(30f, 84f, 890f, 22f),
            $"Frame {inspection.FrameId}  |  Speed {manager.CurrentTimeSpeed}  |  Keyframe {inspection.KeyframeFrameId}  |  Segment offset {inspection.SegmentOffset}");
        GUI.Label(new Rect(30f, 106f, 320f, 18f), $"Historical entities ({inspection.Entities.Count})");

        var listRect = new Rect(30f, 126f, 330f, 130f);
        var listContent = new Rect(0f, 0f, 305f, Mathf.Max(1, inspection.Entities.Count) * 22f);
        historyEntityListScroll = GUI.BeginScrollView(listRect, historyEntityListScroll, listContent);
        for (var index = 0; index < inspection.Entities.Count; index++)
        {
            var entity = inspection.Entities[index];
            var selected = entity.EntityId == selectedHistoryEntityId;
            var label = $"{entity.EntityId}: {(entity.IsExist ? "exists" : "absent")}";
            if (GUI.Toggle(new Rect(0f, index * 22f, 295f, 20f), selected, label, "Button"))
            {
                selectedHistoryEntityId = entity.EntityId;
            }
        }
        GUI.EndScrollView();

        DrawSelectedHistoryEntity(inspection);
    }

    private void DrawSelectedHistoryEntity(RewindFrameInspection inspection)
    {
        if (inspection.Entities.Count == 0)
        {
            return;
        }

        RewindEntityFrameInspection selected = null;
        for (var i = 0; i < inspection.Entities.Count; i++)
        {
            if (inspection.Entities[i].EntityId == selectedHistoryEntityId)
            {
                selected = inspection.Entities[i];
                break;
            }
        }

        selected ??= inspection.Entities[0];
        selectedHistoryEntityId = selected.EntityId;
        var instanceName = selected.GameObjectRef != null
            ? selected.GameObjectRef.name
            : "not materialized";
        GUI.Label(new Rect(380f, 106f, 520f, 20f), $"Selected {selected.EntityId}: {instanceName}");
        GUI.Label(new Rect(380f, 128f, 520f, 20f), $"Target existence: {selected.IsExist}; lifecycle changes: {selected.LifecycleChanges.Count}");
        GUI.Label(new Rect(380f, 150f, 520f, 20f), $"Rebuild: {DisplayRecipe(selected.RebuildRecipe)}");
        if (TryReadTransformPosition(selected, out var position))
        {
            GUI.Label(new Rect(380f, 172f, 520f, 20f), $"Historical local position: {position}");
            GUI.Label(new Rect(380f, 194f, 520f, 20f), "Cyan Scene gizmo: selected historical position and trace.");
        }
        else
        {
            GUI.Label(new Rect(380f, 154f, 520f, 20f), "No Transform channel in this selected historical entity.");
        }
    }

    private void OnDrawGizmos()
    {
        if (!Application.isPlaying || manager == null || selectedHistoryEntityId <= 0 ||
            manager.CurrentTimelineFrameId < 0)
        {
            return;
        }

        RefreshSelectedHistoryTrace();
        if (selectedHistoryTrace.Count == 0)
        {
            return;
        }

        Gizmos.color = Color.cyan;
        for (var i = 1; i < selectedHistoryTrace.Count; i++)
        {
            Gizmos.DrawLine(selectedHistoryTrace[i - 1], selectedHistoryTrace[i]);
        }

        Gizmos.DrawWireSphere(selectedHistoryTrace[selectedHistoryTrace.Count - 1], 0.18f);
    }

    private void RefreshSelectedHistoryTrace()
    {
        var currentFrameId = manager.CurrentTimelineFrameId;
        if (traceFrameId == currentFrameId && traceEntityId == selectedHistoryEntityId)
        {
            return;
        }

        traceFrameId = currentFrameId;
        traceEntityId = selectedHistoryEntityId;
        selectedHistoryTrace.Clear();
        var firstFrame = Math.Max(manager.OldestTimelineFrameId, currentFrameId - 119);
        for (var frameId = firstFrame; frameId <= currentFrameId; frameId++)
        {
            if (!manager.TryInspectGlobalFrame(frameId, out var inspection))
            {
                continue;
            }

            for (var i = 0; i < inspection.Entities.Count; i++)
            {
                var entity = inspection.Entities[i];
                if (entity.EntityId != selectedHistoryEntityId)
                {
                    continue;
                }

                if (entity.IsExist && TryReadTransformPosition(entity, out var position))
                {
                    selectedHistoryTrace.Add(position);
                }

                break;
            }
        }
    }

    private static bool TryReadTransformPosition(RewindEntityFrameInspection entity, out Vector3 position)
    {
        position = default;
        for (var i = 0; i < entity.ResolvedChannels.Count; i++)
        {
            var channel = entity.ResolvedChannels[i];
            if (channel.ChannelId != "unity.transform/v1" || channel.Version != 1 || channel.Payload == null)
            {
                continue;
            }

            var reader = new RewindStateReader(new ArraySegment<byte>(channel.Payload));
            position = reader.ReadVector3();
            return true;
        }

        return false;
    }

    private static string DisplayRecipe(RebuildRecipe recipe)
    {
        if (!string.IsNullOrWhiteSpace(recipe.FactoryKey))
        {
            return $"factory {recipe.FactoryKey}, sequence {recipe.SpawnSequence}";
        }

        return string.IsNullOrWhiteSpace(recipe.AssetOrSceneBindingKey)
            ? "none"
            : recipe.AssetOrSceneBindingKey;
    }
}
