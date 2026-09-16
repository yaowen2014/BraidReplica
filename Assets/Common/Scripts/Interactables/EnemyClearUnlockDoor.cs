using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(Collider2D))]
public sealed class EnemyClearUnlockDoor : MonoBehaviour, IRewindEntityStateChannel, IRewindPostRestore
{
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
    private EnemyPatrol[] resolvedTrackedEnemies = Array.Empty<EnemyPatrol>();
    private float closedPanelLocalY;
    private float openPanelLocalY;
    private float panelMoveSpeed;

    public bool IsUnlocked { get; private set; }
    public string ChannelId => "game.enemy-clear-unlock-door/v1";
    public int Version => 1;

    public void WriteFullState(RewindStateWriter writer)
    {
        writer.WriteBool(IsUnlocked);
        writer.WriteInt32(RemainingAliveEnemyCount);
        writer.WriteInt32(DeadEnemyCount);
        writer.WriteSingle(panelRenderer != null ? panelRenderer.transform.localPosition.y : closedPanelLocalY);
    }

    public void ApplyFullState(ref RewindStateReader reader)
    {
        IsUnlocked = reader.ReadBool();
        RemainingAliveEnemyCount = reader.ReadInt32();
        DeadEnemyCount = reader.ReadInt32();
        var panelY = reader.ReadSingle();
        restoredPanelLocalY = panelY;
    }
    public int RemainingAliveEnemyCount { get; private set; }
    public int DeadEnemyCount { get; private set; }
    private float restoredPanelLocalY;

    public void SynchronizeRewindDerivedState()
    {
        ResolveReferences();
        ApplyDoorState();
        SetPanelLocalY(restoredPanelLocalY);
    }

    private void Awake()
    {
        RewindFrameworkChannelBootstrap.EnsureTransformChannel(gameObject);

        ResolveReferences();
        CachePanelMotionAnchors();
        RefreshState();
        ApplyCurrentStateImmediate();
        restoredPanelLocalY = panelRenderer != null ? panelRenderer.transform.localPosition.y : closedPanelLocalY;
    }

    private void OnEnable()
    {
        ResolveReferences();
        CachePanelMotionAnchors();
        RefreshState();
        ApplyCurrentStateImmediate();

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
