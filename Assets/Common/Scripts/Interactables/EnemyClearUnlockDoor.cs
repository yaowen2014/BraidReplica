using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(Collider2D))]
public sealed class EnemyClearUnlockDoor : MonoBehaviour, IRewindable
{
    private struct Snapshot
    {
        public bool IsUnlocked;
        public bool ColliderEnabled;
        public int RemainingAliveEnemyCount;
        public int DeadEnemyCount;
        public float PanelLocalY;
    }

    private sealed class SnapshotCodec : IRewindStateCodec<Snapshot>
    {
        public string CodecId => "enemy-clear-door/v1";
        public int Version => 1;
        public int KeyframeInterval => 300;
        public bool StatesEqual(in Snapshot a, in Snapshot b) => a.IsUnlocked == b.IsUnlocked && a.ColliderEnabled == b.ColliderEnabled && a.RemainingAliveEnemyCount == b.RemainingAliveEnemyCount && a.DeadEnemyCount == b.DeadEnemyCount && a.PanelLocalY == b.PanelLocalY;
        public void WriteKeyframe(in Snapshot a, in Snapshot b, RewindStateWriter w) { Write(in a, w); Write(in b, w); }
        public void WriteDifference(in Snapshot a, in Snapshot b, RewindStateWriter w) => WriteKeyframe(in a, in b, w);
        public void ApplyKeyframe(ref Snapshot s, ref RewindStateReader r, bool forward) { var a = Read(ref r); var b = Read(ref r); s = forward ? b : a; }
        public void ApplyDifference(ref Snapshot s, ref RewindStateReader r, bool forward) => ApplyKeyframe(ref s, ref r, forward);
        private static void Write(in Snapshot s, RewindStateWriter w) { w.WriteBool(s.IsUnlocked); w.WriteBool(s.ColliderEnabled); w.WriteInt32(s.RemainingAliveEnemyCount); w.WriteInt32(s.DeadEnemyCount); w.WriteSingle(s.PanelLocalY); }
        private static Snapshot Read(ref RewindStateReader r) => new() { IsUnlocked = r.ReadBool(), ColliderEnabled = r.ReadBool(), RemainingAliveEnemyCount = r.ReadInt32(), DeadEnemyCount = r.ReadInt32(), PanelLocalY = r.ReadSingle() };
    }

    [SerializeField] private bool trackAllSceneEnemies = true;
    [SerializeField] private EnemyPatrol[] trackedEnemies = Array.Empty<EnemyPatrol>();
    [SerializeField] private Collider2D blockingCollider;
    [SerializeField] private SpriteRenderer borderRenderer;
    [SerializeField] private SpriteRenderer panelRenderer;
    [SerializeField] [Min(0.01f)] private float openDuration = 0.18f;
    [SerializeField] private SpriteRenderer[] aliveSlotRenderers = Array.Empty<SpriteRenderer>();
    [SerializeField] private SpriteRenderer[] deadSlotRenderers = Array.Empty<SpriteRenderer>();
    [SerializeField] private SpriteRenderer[] deadCrossSlotRenderers = Array.Empty<SpriteRenderer>();

    private readonly HashSet<EnemyPatrol> uniqueEnemies = new();
    private RewindStateTimeline<Snapshot> history;
    private EnemyPatrol[] resolvedTrackedEnemies = Array.Empty<EnemyPatrol>();
    private float closedPanelLocalY;
    private float openPanelLocalY;
    private float panelMoveSpeed;

    public bool IsUnlocked { get; private set; }
    public int RemainingAliveEnemyCount { get; private set; }
    public int DeadEnemyCount { get; private set; }

    private void Awake()
    {
        ResolveReferences();
        CachePanelMotionAnchors();
        RefreshState();
        ApplyCurrentStateImmediate();
        EnsureBuffer();
    }

    private void OnEnable()
    {
        ResolveReferences();
        CachePanelMotionAnchors();
        RefreshState();
        ApplyCurrentStateImmediate();

        var manager = TimeRewindManager.Instance;
        if (manager != null)
        {
            manager.Register(this);
            EnsureBuffer();
        }
    }

    private void Update()
    {
        var manager = TimeRewindManager.Instance;
        if (manager != null && !manager.ShouldAdvanceWorldSimulation(this))
        {
            return;
        }

        RefreshState();
        AdvancePanelTowardsTarget();
    }

    private void OnDisable()
    {
        if (TimeRewindManager.Instance != null)
        {
            TimeRewindManager.Instance.Unregister(this);
        }
    }

    private void Reset()
    {
        ResolveReferences();
        CachePanelMotionAnchors();
        RefreshState();
        ApplyCurrentStateImmediate();
    }

    private void OnValidate()
    {
        ResolveReferences();
        CachePanelMotionAnchors();
        RefreshState();
        ApplyCurrentStateImmediate();
    }

    public void CaptureSnapshot()
    {
        EnsureBuffer();
        if (history == null)
        {
            return;
        }

        history.Capture(CreateSnapshot());
    }

    public void StepBackward()
    {
        var snapshot = CreateSnapshot();
        if (history == null || !history.Restore(true, ref snapshot))
        {
            return;
        }

        ApplySnapshot(snapshot);
    }

    public void StepForward()
    {
        var snapshot = CreateSnapshot();
        if (history == null || !history.Restore(false, ref snapshot))
        {
            return;
        }

        ApplySnapshot(snapshot);
    }

    public void OnRewindStart()
    {
        history?.BeginRestore(TimeRewindManager.Instance != null ? TimeRewindManager.Instance.CurrentTimelineFrameId : -1);
    }

    public void OnRewindEnd()
    {
    }

    private void ApplySnapshot(in Snapshot snapshot)
    {
        IsUnlocked = snapshot.IsUnlocked;
        RemainingAliveEnemyCount = snapshot.RemainingAliveEnemyCount;
        DeadEnemyCount = snapshot.DeadEnemyCount;

        if (blockingCollider != null)
        {
            blockingCollider.enabled = snapshot.ColliderEnabled;
        }

        ApplySlotVisualState();
        SetPanelLocalY(snapshot.PanelLocalY);
    }

    private void ResolveReferences()
    {
        if (blockingCollider == null)
        {
            blockingCollider = GetComponent<Collider2D>();
        }

        if (borderRenderer == null)
        {
            var borderTransform = transform.Find("Border");
            if (borderTransform != null)
            {
                borderRenderer = borderTransform.GetComponent<SpriteRenderer>();
            }
        }

        if (panelRenderer == null)
        {
            var panelTransform = transform.Find("Panel");
            if (panelTransform != null)
            {
                panelRenderer = panelTransform.GetComponent<SpriteRenderer>();
            }
        }
    }

    private void CachePanelMotionAnchors()
    {
        if (panelRenderer == null)
        {
            closedPanelLocalY = 0f;
            openPanelLocalY = 0f;
            panelMoveSpeed = 0f;
            return;
        }

        closedPanelLocalY = panelRenderer.transform.localPosition.y;
        openPanelLocalY = closedPanelLocalY;
        if (borderRenderer != null)
        {
            var panelPosition = panelRenderer.transform.position;
            var targetWorldY = borderRenderer.bounds.center.y - borderRenderer.bounds.extents.y - panelRenderer.bounds.extents.y;
            var targetLocalPosition = transform.InverseTransformPoint(new Vector3(panelPosition.x, targetWorldY, panelPosition.z));
            openPanelLocalY = targetLocalPosition.y;
        }

        var travelDistance = Mathf.Abs(openPanelLocalY - closedPanelLocalY);
        panelMoveSpeed = travelDistance <= Mathf.Epsilon ? 0f : travelDistance / Mathf.Max(0.01f, openDuration);
    }

    private Snapshot CreateSnapshot() => new() { IsUnlocked = IsUnlocked, ColliderEnabled = blockingCollider != null && blockingCollider.enabled, RemainingAliveEnemyCount = RemainingAliveEnemyCount, DeadEnemyCount = DeadEnemyCount, PanelLocalY = panelRenderer != null ? panelRenderer.transform.localPosition.y : 0f };

    private void EnsureBuffer()
    {
        if (history != null)
        {
            return;
        }

        var manager = TimeRewindManager.Instance;
        if (manager != null)
        {
            history = new RewindStateTimeline<Snapshot>(this, manager.HistoryStore, new SnapshotCodec());
        }
    }

    private void RefreshState()
    {
        ResolveTrackedEnemies();
        var totalEnemyCount = CountTrackedEnemies();
        var aliveEnemyCount = CountAliveEnemies();
        var deadEnemyCount = Mathf.Clamp(totalEnemyCount - aliveEnemyCount, 0, GetProgressSlotCount());
        var shouldUnlock = aliveEnemyCount == 0 && totalEnemyCount > 0;
        if (aliveEnemyCount == RemainingAliveEnemyCount &&
            deadEnemyCount == DeadEnemyCount &&
            shouldUnlock == IsUnlocked)
        {
            return;
        }

        RemainingAliveEnemyCount = aliveEnemyCount;
        DeadEnemyCount = deadEnemyCount;
        IsUnlocked = shouldUnlock;
        ApplyDoorState();
    }

    private void ResolveTrackedEnemies()
    {
        uniqueEnemies.Clear();
        if (trackAllSceneEnemies)
        {
            var sceneEnemies = FindObjectsByType<EnemyPatrol>(FindObjectsSortMode.None);
            for (var i = 0; i < sceneEnemies.Length; i++)
            {
                if (sceneEnemies[i] != null)
                {
                    uniqueEnemies.Add(sceneEnemies[i]);
                }
            }
        }
        else
        {
            for (var i = 0; i < trackedEnemies.Length; i++)
            {
                if (trackedEnemies[i] != null)
                {
                    uniqueEnemies.Add(trackedEnemies[i]);
                }
            }
        }

        resolvedTrackedEnemies = new EnemyPatrol[uniqueEnemies.Count];
        uniqueEnemies.CopyTo(resolvedTrackedEnemies);
    }

    private int CountTrackedEnemies()
    {
        var trackedCount = 0;
        for (var i = 0; i < resolvedTrackedEnemies.Length; i++)
        {
            if (resolvedTrackedEnemies[i] != null)
            {
                trackedCount++;
            }
        }

        return trackedCount;
    }

    private int CountAliveEnemies()
    {
        var aliveEnemyCount = 0;
        for (var i = 0; i < resolvedTrackedEnemies.Length; i++)
        {
            var enemy = resolvedTrackedEnemies[i];
            if (enemy == null)
            {
                continue;
            }

            if (enemy.gameObject.activeInHierarchy && enemy.IsPresentInTimeline && !enemy.IsDead)
            {
                aliveEnemyCount++;
            }
        }

        return aliveEnemyCount;
    }

    private void ApplyCurrentStateImmediate()
    {
        ApplyDoorState();
        SetPanelLocalY(IsUnlocked ? openPanelLocalY : closedPanelLocalY);
    }

    private void ApplyDoorState()
    {
        if (blockingCollider != null)
        {
            blockingCollider.enabled = !IsUnlocked;
        }

        ApplySlotVisualState();
    }

    private void ApplySlotVisualState()
    {
        var slotCount = GetProgressSlotCount();
        for (var i = 0; i < slotCount; i++)
        {
            var isDead = i < DeadEnemyCount;
            SetRendererEnabled(aliveSlotRenderers[i], !isDead);
            SetRendererEnabled(deadSlotRenderers[i], isDead);
            SetRendererEnabled(deadCrossSlotRenderers[i], isDead);
        }
    }

    private void AdvancePanelTowardsTarget()
    {
        if (panelRenderer == null || panelMoveSpeed <= 0f)
        {
            return;
        }

        var panelTransform = panelRenderer.transform;
        var currentLocalPosition = panelTransform.localPosition;
        var targetLocalY = IsUnlocked ? openPanelLocalY : closedPanelLocalY;
        var nextLocalY = Mathf.MoveTowards(currentLocalPosition.y, targetLocalY, panelMoveSpeed * Time.deltaTime);
        if (Mathf.Approximately(currentLocalPosition.y, nextLocalY))
        {
            return;
        }

        currentLocalPosition.y = nextLocalY;
        panelTransform.localPosition = currentLocalPosition;
    }

    private void SetPanelLocalY(float localY)
    {
        if (panelRenderer == null)
        {
            return;
        }

        var panelTransform = panelRenderer.transform;
        var localPosition = panelTransform.localPosition;
        localPosition.y = localY;
        panelTransform.localPosition = localPosition;
    }

    private int GetProgressSlotCount()
    {
        return Mathf.Min(aliveSlotRenderers.Length, deadSlotRenderers.Length, deadCrossSlotRenderers.Length);
    }

    private static void SetRendererEnabled(SpriteRenderer renderer, bool enabled)
    {
        if (renderer != null)
        {
            renderer.enabled = enabled;
        }
    }
}
