using UnityEngine;

/// <summary>
/// Compatibility component retained for prefabs authored against the former
/// component-local rewind system. Rigidbody2D state now belongs exclusively
/// to <see cref="RewindRigidbody2DStateChannel"/> on the same RewindEntity.
/// </summary>
[RequireComponent(typeof(Rigidbody2D))]
public sealed class RewindableRigidbody2D : MonoBehaviour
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
        RewindFrameworkChannelBootstrap.EnsureRigidbody2DChannel(gameObject);
    }
}
