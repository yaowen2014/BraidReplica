using UnityEngine;

/// <summary>
/// Compatibility component retained for existing prefabs. Transform history is
/// no longer component-owned: this component only upgrades its GameObject to
/// the framework Transform channel and never registers as IRewindable.
/// </summary>
public sealed class RewindableTransform : MonoBehaviour
{
    private void Awake()
    {
        EnsureCentralizedChannel();
    }

    private void OnEnable()
    {
        EnsureCentralizedChannel();
    }

    private void EnsureCentralizedChannel()
    {
        RewindFrameworkChannelBootstrap.EnsureTransformChannel(gameObject);
    }
}
