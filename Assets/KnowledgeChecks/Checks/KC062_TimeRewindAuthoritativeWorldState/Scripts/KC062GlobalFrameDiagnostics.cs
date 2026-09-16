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
        RecordCurrentFrame();
        if (recordedFrameId < 0)
        {
            automatedScenario = null;
            yield break;
        }

        for (var i = 0; i < 12; i++) yield return new WaitForFixedUpdate();
        futureFrameId = manager.NextTimelineFrameId - 1;
        if (!manager.TryRestoreGlobalFrame(recordedFrameId))
        {
            Summary = $"FAIL: automated direct restore of frame {recordedFrameId} failed.";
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
        yield return WaitForBranchedCapture();
        var discarded = !manager.TryInspectGlobalFrame(futureFrameId, out _);
        Summary = discarded
            ? $"PASS: automated direct restore and branch truncation succeeded at frame {recordedFrameId}."
            : $"FAIL: automated branch retained future frame {futureFrameId}.";
        automatedScenario = null;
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
        GUI.Box(new Rect(16f, 16f, 920f, 50f), "KC062 Global Frame Diagnostics");
        GUI.Label(new Rect(30f, 40f, 890f, 22f), Summary);
    }
}
