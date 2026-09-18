using UnityEngine;

[RequireComponent(typeof(PlayerController))]
[RewindState("game.player-key-state/v1")]
public sealed partial class PlayerKeyState : MonoBehaviour, IRewindPostRestore
{
    [SerializeField] private PlayerHeldKeyVisual heldKeyVisual;

    private RewindEntity rewindEntity;
    [RewindField] private bool hasRewindableKey;
    // IgnoreTimeRewind keys intentionally remain outside the rewind timeline.
    private bool hasIgnoreTimeRewindKey;

    public bool HasKey => hasRewindableKey || hasIgnoreTimeRewindKey;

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

    public bool TryAcquireKey(bool ignoreTimeRewind)
    {
        if (HasKey)
        {
            return false;
        }

        if (ignoreTimeRewind)
        {
            hasIgnoreTimeRewindKey = true;
            hasRewindableKey = false;
        }
        else
        {
            hasRewindableKey = true;
        }

        ApplyVisuals();
        return true;
    }

    public bool TryConsumeKey(out bool consumedIgnoreTimeRewind)
    {
        consumedIgnoreTimeRewind = false;
        if (hasIgnoreTimeRewindKey)
        {
            consumedIgnoreTimeRewind = true;
            hasIgnoreTimeRewindKey = false;
            hasRewindableKey = false;
            ApplyVisuals();
            return true;
        }

        if (!hasRewindableKey)
        {
            return false;
        }

        hasRewindableKey = false;
        ApplyVisuals();
        return true;
    }

    private void Update()
    {
        // Normal derived sync also runs while gameplay input is paused.
        ApplyVisuals();
    }

    private void ResolveHeldKeyVisual()
    {
        if (heldKeyVisual == null)
        {
            heldKeyVisual = GetComponent<PlayerHeldKeyVisual>();
        }
    }

    private void ApplyVisuals()
    {
        ResolveHeldKeyVisual();
        if (heldKeyVisual == null)
        {
            return;
        }

        if (HasKey)
        {
            heldKeyVisual.SyncAppearanceFromSceneKey();
        }

        heldKeyVisual.SetIgnoreTimeRewindEffect(hasIgnoreTimeRewindKey);
        heldKeyVisual.SetVisible(HasKey);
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
