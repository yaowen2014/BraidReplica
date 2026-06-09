using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(Collider2D))]
public sealed class EnemyClearUnlockDoor : MonoBehaviour
{
    [SerializeField] private bool trackAllSceneEnemies = true;
    [SerializeField] private EnemyPatrol[] trackedEnemies = Array.Empty<EnemyPatrol>();
    [SerializeField] private Collider2D blockingCollider;
    [SerializeField] private SpriteRenderer lockedVisual;
    [SerializeField] private SpriteRenderer unlockedVisual;
    [SerializeField] private TextMesh remainingCountText;

    private readonly HashSet<EnemyPatrol> uniqueEnemies = new();
    private EnemyPatrol[] resolvedTrackedEnemies = Array.Empty<EnemyPatrol>();

    public bool IsUnlocked { get; private set; }
    public int RemainingAliveEnemyCount { get; private set; }

    private void Awake()
    {
        ResolveReferences();
        ResolveTrackedEnemies();
        RefreshState();
    }

    private void OnEnable()
    {
        ResolveReferences();
        ResolveTrackedEnemies();
        RefreshState();
    }

    private void LateUpdate()
    {
        RefreshState();
    }

    private void Reset()
    {
        ResolveReferences();
        ApplyVisualState();
    }

    private void OnValidate()
    {
        ResolveReferences();
        ResolveTrackedEnemies();
        ApplyVisualState();
    }

    private void ResolveReferences()
    {
        if (blockingCollider == null)
        {
            blockingCollider = GetComponent<Collider2D>();
        }

        if (remainingCountText == null)
        {
            remainingCountText = GetComponentInChildren<TextMesh>(true);
        }
    }

    private void RefreshState()
    {
        var aliveEnemyCount = CountAliveEnemies();
        var shouldUnlock = aliveEnemyCount == 0;
        if (aliveEnemyCount == RemainingAliveEnemyCount && shouldUnlock == IsUnlocked)
        {
            return;
        }

        RemainingAliveEnemyCount = aliveEnemyCount;
        IsUnlocked = shouldUnlock;
        ApplyVisualState();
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

    private int CountAliveEnemies()
    {
        if (trackAllSceneEnemies && resolvedTrackedEnemies.Length == 0)
        {
            ResolveTrackedEnemies();
        }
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

    private void ApplyVisualState()
    {
        if (blockingCollider != null)
        {
            blockingCollider.enabled = !IsUnlocked;
        }

        if (lockedVisual != null)
        {
            lockedVisual.enabled = !IsUnlocked;
        }

        if (unlockedVisual != null)
        {
            unlockedVisual.enabled = IsUnlocked;
        }

        if (remainingCountText != null)
        {
            remainingCountText.text = RemainingAliveEnemyCount.ToString();
        }
    }
}
