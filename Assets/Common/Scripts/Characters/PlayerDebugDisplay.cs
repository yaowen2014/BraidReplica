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
    private const float ContactMarkerSize = 0.08f;

    private static readonly int GroundedHash = Animator.StringToHash("Grounded");

    private PlayerController playerController;
    private Rigidbody2D body;
    private Collider2D bodyCollider;
    private SpriteRenderer playerSpriteRenderer;
    private Animator animator;
    private TextMesh textMesh;
    private GameObject textObject;
    private GameObject contactMarkerObject;
    private SpriteRenderer contactMarkerRenderer;
    private readonly ContactPoint2D[] groundContacts = new ContactPoint2D[8];

    private static Sprite contactMarkerSprite;

    private void Awake()
    {
        playerController = GetComponent<PlayerController>();
        body = GetComponent<Rigidbody2D>();
        bodyCollider = GetComponent<Collider2D>();
        playerSpriteRenderer = GetComponent<SpriteRenderer>();
        animator = GetComponent<Animator>();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        CreateTextMesh();
        CreateContactMarker();
#endif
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
        var hasBottomGroundContact = playerController != null && playerController.LastHasBottomGroundContact;
        var isContactAtOrBelowFeet = playerController != null
            ? FormatNullableBoolean(playerController.LastIsContactAtOrBelowFeet)
            : "N/A";
        var hasGroundContact = TryGetGroundContact(out var groundContact);
        var contactOffsetLabel = hasGroundContact
            ? (groundContact.point.y - bodyCollider.bounds.min.y).ToString("F3")
            : "N/A";
        textMesh.text =
            $"Anim: {GetCurrentAnimationLabel()}\n" +
            $"Animator Grounded: {animatorGrounded}\n" +
            $"Controller IsGrounded: {controllerGrounded}\n" +
            $"HasBottomGroundContact: {hasBottomGroundContact}\n" +
            $"IsContactAtOrBelowFeet: {isContactAtOrBelowFeet}\n" +
            $"Velocity: X {velocity.x:F2} / Y {velocity.y:F2}\n" +
            $"Ground Contact Y Offset: {contactOffsetLabel}";

        UpdateContactMarker(hasGroundContact, groundContact.point);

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

    private static string FormatNullableBoolean(bool? value)
    {
        return value.HasValue ? value.Value.ToString() : "N/A";
    }

    private bool TryGetGroundContact(out ContactPoint2D groundContact)
    {
        return GroundConnectivity2D.TryGetWalkableGroundContact(
            body,
            bodyCollider,
            groundContacts,
            ShouldIgnoreGroundHit,
            playerController != null
                ? playerController.MinimumWalkableGroundNormalY
                : GroundConnectivity2D.GetMinimumGroundNormalYForSlopeAngle(50f),
            out groundContact);
    }

    private static bool ShouldIgnoreGroundHit(Collider2D collider)
    {
        return collider != null && CommonEnemyResolver.TryResolve(collider, out _);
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

    private void CreateContactMarker()
    {
        if (contactMarkerObject != null)
        {
            return;
        }

        if (contactMarkerSprite == null)
        {
            contactMarkerSprite = Sprite.Create(
                Texture2D.whiteTexture,
                new Rect(0f, 0f, 1f, 1f),
                new Vector2(0.5f, 0.5f),
                1f);
            contactMarkerSprite.name = "PlayerDebugGroundContactMarker";
            contactMarkerSprite.hideFlags = HideFlags.DontSave;
        }

        contactMarkerObject = new GameObject("GroundContactMarker");
        contactMarkerObject.transform.SetParent(transform, false);
        contactMarkerObject.transform.localScale = Vector3.one * ContactMarkerSize;
        contactMarkerRenderer = contactMarkerObject.AddComponent<SpriteRenderer>();
        contactMarkerRenderer.sprite = contactMarkerSprite;
        contactMarkerRenderer.color = Color.red;
        contactMarkerRenderer.sortingLayerID = playerSpriteRenderer != null
            ? playerSpriteRenderer.sortingLayerID
            : 0;
        contactMarkerRenderer.sortingOrder = playerSpriteRenderer != null
            ? playerSpriteRenderer.sortingOrder + 101
            : 101;
        contactMarkerObject.SetActive(false);
    }

    private void UpdateContactMarker(bool hasGroundContact, Vector2 contactPoint)
    {
        if (contactMarkerObject == null)
        {
            return;
        }

        contactMarkerObject.SetActive(hasGroundContact);
        if (hasGroundContact)
        {
            contactMarkerObject.transform.position = new Vector3(contactPoint.x, contactPoint.y, transform.position.z);
        }
    }

    private void SetVisible(bool isVisible)
    {
        if (textObject != null)
        {
            textObject.SetActive(isVisible);
        }

        if (!isVisible && contactMarkerObject != null)
        {
            contactMarkerObject.SetActive(false);
        }
    }
}
