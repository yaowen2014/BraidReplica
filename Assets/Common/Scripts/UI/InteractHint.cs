using TMPro;
using UnityEngine;

/// <summary>
/// Base behaviour for a player-facing interaction hint: it follows an anchor above the
/// player's head and blinks on a configurable cycle. Trigger conditions deliberately live
/// outside this component (<see cref="InteractHintService"/>), so a hint prefab only has to
/// describe how it looks.
/// </summary>
[DisallowMultipleComponent]
public sealed class InteractHint : MonoBehaviour
{
    private const string DefaultHintSocketName = "HintSocket";

    [Header("Follow")]
    [SerializeField] private PlayerController targetPlayer;
    [SerializeField] private string hintSocketName = DefaultHintSocketName;
    [SerializeField] private Vector3 worldOffset = Vector3.zero;

    [Header("Blink")]
    [Tooltip("One full visible → hidden → visible cycle, in seconds.")]
    [SerializeField, Min(0.05f)] private float blinkCycleSeconds = 1f;
    [Tooltip("Fraction of the cycle the hint stays visible (0.7 = visible 70% of the time).")]
    [SerializeField, Range(0.05f, 1f)] private float blinkVisibleFraction = 0.7f;
    [SerializeField] private bool useUnscaledTime = true;

    private SpriteRenderer[] spriteRenderers;
    private TMP_Text[] labels;
    private Transform resolvedSocket;
    private bool isVisible;
    private bool isRenderOn = true;

    public bool IsVisible => isVisible;

    public float BlinkCycleSeconds
    {
        get => blinkCycleSeconds;
        set => blinkCycleSeconds = Mathf.Max(0.05f, value);
    }

    public float BlinkVisibleFraction
    {
        get => blinkVisibleFraction;
        set => blinkVisibleFraction = Mathf.Clamp(value, 0.05f, 1f);
    }

    private void Awake()
    {
        CacheRenderers();
        ApplyBlinkState(true);
        Hide();
    }

    private void LateUpdate()
    {
        FollowPlayer();
        UpdateBlink();
    }

    public void Show()
    {
        if (!gameObject.activeSelf)
        {
            gameObject.SetActive(true);
        }

        isVisible = true;
        FollowPlayer();
        ApplyBlinkState(true);
    }

    public void Hide()
    {
        isVisible = false;
        if (gameObject.activeSelf)
        {
            gameObject.SetActive(false);
        }
    }

    public void SetVisible(bool visible)
    {
        if (visible)
        {
            Show();
        }
        else
        {
            Hide();
        }
    }

    private void CacheRenderers()
    {
        spriteRenderers = GetComponentsInChildren<SpriteRenderer>(true);
        labels = GetComponentsInChildren<TMP_Text>(true);
    }

    private void FollowPlayer()
    {
        var player = ResolvePlayer();
        if (player == null)
        {
            return;
        }

        if (resolvedSocket == null)
        {
            resolvedSocket = string.IsNullOrWhiteSpace(hintSocketName)
                ? null
                : player.transform.Find(hintSocketName);
        }

        var anchor = resolvedSocket != null ? resolvedSocket.position : ResolveFallbackAnchor(player);
        transform.position = anchor + worldOffset;
    }

    private Vector3 ResolveFallbackAnchor(PlayerController player)
    {
        // Player prefabs that were created before HintSocket existed still get a usable hint.
        var collider = player.GetComponent<Collider2D>();
        return collider != null
            ? new Vector3(collider.bounds.center.x, collider.bounds.max.y, player.transform.position.z)
            : player.transform.position;
    }

    private PlayerController ResolvePlayer()
    {
        if (targetPlayer == null)
        {
            targetPlayer = FindFirstObjectByType<PlayerController>();
        }

        return targetPlayer;
    }

    private void UpdateBlink()
    {
        if (!isVisible)
        {
            return;
        }

        var cycle = Mathf.Max(0.05f, blinkCycleSeconds);
        var now = useUnscaledTime ? Time.unscaledTime : Time.time;
        var phase = Mathf.Repeat(now, cycle) / cycle;
        ApplyBlinkState(phase < Mathf.Clamp(blinkVisibleFraction, 0.05f, 1f));
    }

    private void ApplyBlinkState(bool visible)
    {
        if (isRenderOn == visible)
        {
            return;
        }

        isRenderOn = visible;
        if (spriteRenderers == null || labels == null)
        {
            CacheRenderers();
        }

        foreach (var renderer in spriteRenderers)
        {
            if (renderer != null)
            {
                renderer.enabled = visible;
            }
        }

        foreach (var label in labels)
        {
            if (label != null)
            {
                label.enabled = visible;
            }
        }
    }
}
