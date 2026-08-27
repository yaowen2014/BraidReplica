using UnityEngine;

/// <summary>
/// Draws the runtime diagnostic label for an <see cref="AmbushRabbitEnemy"/>.
/// The label is disabled by default and is controlled by
/// <see cref="RuntimeDebugDisplayToggle"/>.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(AmbushRabbitEnemy))]
public sealed class AmbushRabbitDebugDisplay : MonoBehaviour
{
    private const float TextHeightOffset = 1.1f;
    private const float CharacterSize = 0.075f;
    private const int FontSize = 40;

    private AmbushRabbitEnemy ambushRabbit;
    private TextMesh textMesh;
    private GameObject textObject;

    private void Awake()
    {
        ambushRabbit = GetComponent<AmbushRabbitEnemy>();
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
        if (!RuntimeDebugDisplayToggle.IsVisible || textMesh == null || ambushRabbit == null)
        {
            return;
        }

        textMesh.text = $"State: {ambushRabbit.CurrentState}\nGrounded: {ambushRabbit.IsGroundedForDebug}\nGround support: {ambushRabbit.HasGroundSupportForDebug}\nHas left ground: {ambushRabbit.HasLeftGroundSinceJumpStartForDebug}\nGrounded lock: {ambushRabbit.GroundedDecisionLockRemainingForDebug:F2}\nVelocity X: {ambushRabbit.HorizontalVelocityForDebug:F2}\nVelocity Y: {ambushRabbit.VerticalVelocityForDebug:F2}";
#endif
    }

    private void CreateTextMesh()
    {
        if (textMesh != null)
        {
            return;
        }

        textObject = new GameObject("DebugText");
        textObject.transform.SetParent(transform, false);
        textObject.transform.localPosition = Vector3.up * TextHeightOffset;
        textObject.transform.localScale = Vector3.one;

        textMesh = textObject.AddComponent<TextMesh>();
        textMesh.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        textMesh.anchor = TextAnchor.LowerCenter;
        textMesh.alignment = TextAlignment.Center;
        textMesh.characterSize = CharacterSize;
        textMesh.fontSize = FontSize;
        textMesh.color = new Color(1f, 0.9f, 0.2f, 1f);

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
