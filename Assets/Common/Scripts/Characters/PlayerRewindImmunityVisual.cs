using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(PlayerController))]
public sealed class PlayerRewindImmunityVisual : MonoBehaviour
{
    [SerializeField, Min(0f)] private float greenParticleMinSpeed = 0.15f;
    [SerializeField, Min(0f)] private float greenParticleMaxSpeed = 0.45f;

    private PlayerController playerController;
    private IgnoreTimeRewindVisual ignoreTimeRewindVisual;

    private void Awake()
    {
        playerController = GetComponent<PlayerController>();
        ignoreTimeRewindVisual = GetComponent<IgnoreTimeRewindVisual>();
        if (ignoreTimeRewindVisual == null && Application.isPlaying)
        {
            ignoreTimeRewindVisual = gameObject.AddComponent<IgnoreTimeRewindVisual>();
            ignoreTimeRewindVisual.SetGreenParticleSpeedRange(
                greenParticleMinSpeed,
                greenParticleMaxSpeed);
        }
    }

    private void OnValidate()
    {
        greenParticleMinSpeed = Mathf.Max(0f, greenParticleMinSpeed);
        greenParticleMaxSpeed = Mathf.Max(greenParticleMinSpeed, greenParticleMaxSpeed);
    }

    private void OnEnable()
    {
        SyncVisualState();
    }

    private void LateUpdate()
    {
        SyncVisualState();
    }

    private void OnDisable()
    {
        if (ignoreTimeRewindVisual != null)
        {
            ignoreTimeRewindVisual.SetExternalActivation(false);
        }
    }

    private void SyncVisualState()
    {
        if (playerController == null)
        {
            playerController = GetComponent<PlayerController>();
        }

        if (ignoreTimeRewindVisual == null)
        {
            ignoreTimeRewindVisual = GetComponent<IgnoreTimeRewindVisual>();
        }

        if (ignoreTimeRewindVisual != null)
        {
            ignoreTimeRewindVisual.SetExternalActivation(
                playerController != null && playerController.IsStandingOnRewindImmunitySupportSurface);
        }
    }
}
