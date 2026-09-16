using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(EnemyPatrol))]
[RewindState("game.enemy-key-state/v1")]
public sealed partial class EnemyKeyState : MonoBehaviour, IRewindEntityReferenceResolver, IRewindPostRestore
{
    [SerializeField] private EnemyHeldKeyVisual heldKeyVisual;

    private RewindEntity rewindEntity;
    [RewindEntityRef] private long heldRewindableKeyEntityId;
    private KeyPickup heldRewindableKey;
    private KeyPickup heldIgnoreTimeRewindKey;

    public bool HasKey => HeldKey != null;
    public KeyPickup HeldKey => heldIgnoreTimeRewindKey != null ? heldIgnoreTimeRewindKey : heldRewindableKey;

    private void Awake()
    {
        ResolveHeldKeyVisual();
        EnsureCentralizedRewindEntity();
        ApplyVisuals();
    }

    private void OnEnable()
    {
        ResolveHeldKeyVisual();
        EnsureCentralizedRewindEntity();
        ApplyVisuals();
    }

    private void Update()
    {
        ApplyVisuals();
    }

    public bool TryAcquireKey(KeyPickup keyPickup, bool ignoreTimeRewind)
    {
        if (keyPickup == null || HasKey)
        {
            return false;
        }

        if (ignoreTimeRewind)
        {
            heldIgnoreTimeRewindKey = keyPickup;
            heldRewindableKey = null;
            heldRewindableKeyEntityId = 0;
        }
        else
        {
            heldRewindableKey = keyPickup;
            heldIgnoreTimeRewindKey = null;
            heldRewindableKeyEntityId = keyPickup.GetComponent<RewindEntity>()?.EntityId ?? 0;
        }

        ApplyVisuals();
        return true;
    }

    public bool DropHeldKey(Vector3 worldPosition)
    {
        var keyPickup = HeldKey;
        if (keyPickup == null)
        {
            return false;
        }

        heldIgnoreTimeRewindKey = null;
        heldRewindableKey = null;
        heldRewindableKeyEntityId = 0;
        keyPickup.ReleaseToScene(worldPosition);
        ApplyVisuals();
        return true;
    }

    public void ResolveRewindEntityReferences(RewindEntityRegistry entityRegistry)
    {
        if (heldIgnoreTimeRewindKey != null)
        {
            heldRewindableKey = null;
            ApplyVisuals();
            return;
        }

        heldRewindableKey = entityRegistry.TryGetComponent<KeyPickup>(heldRewindableKeyEntityId, out var keyPickup)
            ? keyPickup
            : null;
        ApplyVisuals();
    }

    private void ResolveHeldKeyVisual()
    {
        if (heldKeyVisual == null)
        {
            heldKeyVisual = GetComponent<EnemyHeldKeyVisual>();
        }

        if (heldKeyVisual == null && Application.isPlaying)
        {
            heldKeyVisual = gameObject.AddComponent<EnemyHeldKeyVisual>();
        }
    }

    private void ApplyVisuals()
    {
        ResolveHeldKeyVisual();
        if (heldKeyVisual == null)
        {
            return;
        }

        var heldKey = HeldKey;
        if (heldKey != null)
        {
            heldKeyVisual.SyncAppearanceFromKey(heldKey);
        }

        heldKeyVisual.SetVisible(heldKey != null);
    }

    public void SynchronizeRewindDerivedState()
    {
        ApplyVisuals();
    }

    private void EnsureCentralizedRewindEntity()
    {
        rewindEntity = rewindEntity != null ? rewindEntity : GetComponent<RewindEntity>();
        if (rewindEntity == null)
        {
            rewindEntity = gameObject.AddComponent<RewindEntity>();
        }

        if (TimeRewindManager.Instance != null)
        {
            TimeRewindManager.Instance.RegisterEntity(rewindEntity);
        }
    }
}
