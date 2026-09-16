using UnityEngine;

[DefaultExecutionOrder(-950)]
[DisallowMultipleComponent]
public sealed class PlayerDeathWorldFreezeController : MonoBehaviour
{
    [SerializeField] private PlayerController player;
    [SerializeField, Min(0f)] private float freezeDelaySeconds = 1f;

    private float deathElapsedSeconds;

    private void Awake()
    {
        TryResolvePlayer();
    }

    private void OnEnable()
    {
        TryResolvePlayer();
    }

    private void OnDisable()
    {
        ResetFreezeState();
    }

    private void OnDestroy()
    {
        ResetFreezeState();
    }

    private void OnValidate()
    {
        freezeDelaySeconds = Mathf.Max(0f, freezeDelaySeconds);
    }

    private void Update()
    {
        var manager = TimeRewindManager.Instance;
        if (manager == null)
        {
            return;
        }

        if (!TryResolvePlayer())
        {
            ResetFreezeState();
            return;
        }

        if (!player.IsDead)
        {
            ResetFreezeState();
            return;
        }

        if (manager.IsRewinding || manager.IsDeathFreezeActive)
        {
            return;
        }

        deathElapsedSeconds += Time.unscaledDeltaTime;
        // Do not freeze the world at the apex of the player's death launch.
        // The configured delay remains a lower bound, while the player supplies
        // the physically required time for the visible up-and-down motion.
        var requiredPresentationSeconds = Mathf.Max(
            freezeDelaySeconds,
            player.MinimumDeathPresentationSeconds);
        if (deathElapsedSeconds > requiredPresentationSeconds)
        {
            manager.SetDeathFreezeActive(true);
        }
    }

    private bool TryResolvePlayer()
    {
        if (player != null)
        {
            return true;
        }

        var playerObject = GameObject.Find("Player");
        if (playerObject != null)
        {
            player = playerObject.GetComponent<PlayerController>();
        }

        if (player == null)
        {
            player = FindFirstObjectByType<PlayerController>();
        }

        return player != null;
    }

    private void ResetFreezeState()
    {
        deathElapsedSeconds = 0f;

        var manager = TimeRewindManager.Instance;
        if (manager != null)
        {
            manager.SetDeathFreezeActive(false);
        }
    }
}
