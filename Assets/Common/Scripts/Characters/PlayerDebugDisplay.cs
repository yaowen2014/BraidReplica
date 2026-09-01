using UnityEngine;

/// <summary>
/// Draws an optional runtime status label above the player for gameplay debugging.
/// Visibility is shared with other runtime debug displays through
/// <see cref="RuntimeDebugDisplayToggle"/>.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(PlayerController), typeof(Rigidbody2D), typeof(Collider2D))]
[RequireComponent(typeof(Animator))]
public sealed class PlayerDebugDisplay : MonoBehaviour
{
    private const float TextHeightOffset = 0.16f;
    private const float CharacterSize = 0.065f;
    private const int FontSize = 40;

    private static readonly int GroundedHash = Animator.StringToHash("Grounded");

    private PlayerController playerController;
    private Rigidbody2D body;
    private Collider2D bodyCollider;
    private Animator animator;
    private TextMesh textMesh;
    private GameObject textObject;

    private void Awake()
    {
        playerController = GetComponent<PlayerController>();
        body = GetComponent<Rigidbody2D>();
        bodyCollider = GetComponent<Collider2D>();
        animator = GetComponent<Animator>();
        CreateTextMesh();
        SetVisible(RuntimeDebugDisplayToggle.IsVisible);
    }

    private void OnEnable()
    {
        RuntimeDebugDisplayToggle.VisibilityChanged += SetVisible;
    }

    private void OnDisable()
    {
        RuntimeDebugDisplayToggle.VisibilityChanged -= SetVisible;
    }

    private void LateUpdate()
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (!RuntimeDebugDisplayToggle.IsVisible || textMesh == null || body == null || bodyCollider == null)
        {
            return;
        }

        var velocity = body.linearVelocity;
        var controllerGrounded = playerController != null && playerController.IsGrounded;
        var animatorGrounded = animator != null && animator.GetBool(GroundedHash);
        textMesh.text =
            $"Anim: {GetCurrentAnimationLabel()}\n" +
            $"Animator Grounded: {animatorGrounded}\n" +
            $"Controller IsGrounded: {controllerGrounded}\n" +
            $"Velocity: X {velocity.x:F2} / Y {velocity.y:F2}";

        var bounds = bodyCollider.bounds;
        textObject.transform.position = new Vector3(
            bounds.center.x,
            bounds.max.y + TextHeightOffset,
            transform.position.z);
#endif
    }

    private string GetCurrentAnimationLabel()
    {
        if (animator == null)
        {
            return "(no Animator)";
        }

        var clips = animator.GetCurrentAnimatorClipInfo(0);
        if (clips.Length > 0 && clips[0].clip != null)
        {
            return clips[0].clip.name;
        }

        return $"State #{animator.GetCurrentAnimatorStateInfo(0).fullPathHash}";
    }

    private void CreateTextMesh()
    {
        if (textMesh != null)
        {
            return;
        }

        textObject = new GameObject("DebugText");
        textObject.transform.SetParent(transform, false);
        textObject.transform.localScale = Vector3.one;

        textMesh = textObject.AddComponent<TextMesh>();
        textMesh.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        textMesh.anchor = TextAnchor.LowerCenter;
        textMesh.alignment = TextAlignment.Center;
        textMesh.characterSize = CharacterSize;
        textMesh.fontSize = FontSize;
        textMesh.color = new Color(0.6f, 0.95f, 1f, 1f);

        var renderer = textObject.GetComponent<MeshRenderer>();
        renderer.sortingOrder = 100;
    }

    private void SetVisible(bool isVisible)
    {
        if (textObject != null)
        {
            textObject.SetActive(isVisible);
        }
    }
}
