using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// Base behaviour for a player-facing interaction hint: it follows an anchor above the
/// player's head and, once per cycle, briefly fades out to a minimum alpha and fades back.
/// Trigger conditions deliberately live outside this component
/// (<see cref="InteractHintService"/>), so a hint prefab only describes how it looks.
/// </summary>
[DisallowMultipleComponent]
public sealed class InteractHint : MonoBehaviour
{
    private const string DefaultHintSocketName = "HintSocket";
    private const float MinimumSegment = 0.0001f;

    [Header("Follow")]
    [SerializeField] private PlayerController targetPlayer;
    [SerializeField] private string hintSocketName = DefaultHintSocketName;
    [SerializeField] private Vector3 worldOffset = Vector3.zero;

    [Header("Fade Cycle")]
    [Tooltip("One full display cycle: hold at full alpha, fade out, then fade back in.")]
    [SerializeField, Min(0.05f)] private float cycleDurationSeconds = 1f;
    [Tooltip("Lowest alpha reached at the end of the fade-out segment (0.1 = 10% opacity).")]
    [SerializeField, Range(0f, 1f)] private float minimumAlpha = 0.1f;
    [Tooltip("Share of the cycle used to fade out (0.1 = 10%).")]
    [SerializeField, Range(0f, 0.49f)] private float fadeOutFraction = 0.1f;
    [Tooltip("Share of the cycle used to fade back in (0.1 = 10%).")]
    [SerializeField, Range(0f, 0.49f)] private float fadeInFraction = 0.1f;
    [SerializeField] private bool useUnscaledTime = true;

    private readonly List<SpriteRenderer> spriteRenderers = new();
    private readonly List<TMP_Text> labels = new();
    private readonly List<float> baseSpriteAlphas = new();
    private readonly List<float> baseLabelAlphas = new();

    private Transform resolvedSocket;
    private float cycleStartTime;
    private bool isVisible;

    public bool IsVisible => isVisible;

    public float CycleDurationSeconds
    {
        get => cycleDurationSeconds;
        set => cycleDurationSeconds = Mathf.Max(0.05f, value);
    }

    public float MinimumAlpha
    {
        get => minimumAlpha;
        set => minimumAlpha = Mathf.Clamp01(value);
    }

    public float FadeOutFraction
    {
        get => fadeOutFraction;
        set => fadeOutFraction = Mathf.Clamp(value, 0f, 0.49f);
    }

    public float FadeInFraction
    {
        get => fadeInFraction;
        set => fadeInFraction = Mathf.Clamp(value, 0f, 0.49f);
    }

    private void Awake()
    {
        CacheRenderers();
        ApplyAlpha(1f);
        Hide();
    }

    private void LateUpdate()
    {
        FollowPlayer();
        UpdateFade();
    }

    public void Show()
    {
        var wasAlreadyVisible = isVisible && gameObject.activeSelf;
        if (!gameObject.activeSelf)
        {
            gameObject.SetActive(true);
        }

        isVisible = true;
        if (wasAlreadyVisible)
        {
            // Called again while already shown (the service re-asserts state every frame):
            // keep the running cycle instead of restarting it, or the fade would never advance.
            return;
        }

        // Restart the cycle so the hint always appears at full alpha.
        cycleStartTime = Now;
        FollowPlayer();
        ApplyAlpha(1f);
    }

    public void Hide()
    {
        isVisible = false;
        CircleBackToFullAlpha();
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

    private float Now => useUnscaledTime ? Time.unscaledTime : Time.time;

    private void CacheRenderers()
    {
        spriteRenderers.Clear();
        baseSpriteAlphas.Clear();
        foreach (var renderer in GetComponentsInChildren<SpriteRenderer>(true))
        {
            if (renderer == null)
            {
                continue;
            }

            spriteRenderers.Add(renderer);
            // Remember the authored alpha so the fade multiplies it instead of overwriting it.
            baseSpriteAlphas.Add(renderer.color.a);
        }

        labels.Clear();
        baseLabelAlphas.Clear();
        foreach (var label in GetComponentsInChildren<TMP_Text>(true))
        {
            if (label == null)
            {
                continue;
            }

            labels.Add(label);
            baseLabelAlphas.Add(label.alpha);
        }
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
        // Player prefabs created before HintSocket existed still get a usable hint.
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

    private void UpdateFade()
    {
        if (!isVisible)
        {
            return;
        }

        var cycle = Mathf.Max(0.05f, cycleDurationSeconds);
        var elapsed = Mathf.Max(0f, Now - cycleStartTime);
        var phase = Mathf.Repeat(elapsed, cycle) / cycle;
        ApplyAlpha(EvaluateAlpha(phase));
    }

    /// <summary>
    /// Hold at full alpha, fade out to <see cref="minimumAlpha"/>, then fade back up.
    /// With the defaults that is 80% full, 10% fade-out, 10% fade-in.
    /// </summary>
    private float EvaluateAlpha(float phase)
    {
        var fadeOut = Mathf.Clamp(fadeOutFraction, 0f, 0.49f);
        var fadeIn = Mathf.Clamp(fadeInFraction, 0f, 0.49f);
        var hold = Mathf.Max(0f, 1f - fadeOut - fadeIn);

        if (phase < hold)
        {
            return 1f;
        }

        if (phase < hold + fadeOut)
        {
            var t = (phase - hold) / Mathf.Max(fadeOut, MinimumSegment);
            return Mathf.Lerp(1f, minimumAlpha, Mathf.Clamp01(t));
        }

        var fadeInT = (phase - hold - fadeOut) / Mathf.Max(fadeIn, MinimumSegment);
        return Mathf.Lerp(minimumAlpha, 1f, Mathf.Clamp01(fadeInT));
    }

    private void CircleBackToFullAlpha()
    {
        ApplyAlpha(1f);
    }

    private void ApplyAlpha(float factor)
    {
        if (spriteRenderers.Count == 0 && labels.Count == 0)
        {
            CacheRenderers();
        }

        factor = Mathf.Clamp01(factor);
        for (var i = 0; i < spriteRenderers.Count; i++)
        {
            var renderer = spriteRenderers[i];
            if (renderer == null)
            {
                continue;
            }

            var color = renderer.color;
            color.a = baseSpriteAlphas[i] * factor;
            renderer.color = color;
        }

        for (var i = 0; i < labels.Count; i++)
        {
            var label = labels[i];
            if (label == null)
            {
                continue;
            }

            label.alpha = baseLabelAlphas[i] * factor;
        }
    }
}
