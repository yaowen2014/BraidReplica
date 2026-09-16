using UnityEngine;

[DisallowMultipleComponent]
public sealed class ParallaxLayer : MonoBehaviour, IRewindEntityStateChannel
{
    private enum ParallaxActivationMode
    {
        Immediate,
        ActivateNearViewport
    }

    [SerializeField] private bool layerEnabled = true;
    [SerializeField, Min(0f)] private float parallaxFactor = 0.25f;
    [SerializeField] private ParallaxActivationMode activationMode;
    [SerializeField, Min(0f)] private float activationBuffer = 2f;
    [SerializeField] private float startOffsetX;

    private Vector3 initialLocalPosition;
    private bool hasCapturedState;
    private bool hasActivatedParallax;
    private float activationCameraDeltaX;

    public bool IsActivated => hasActivatedParallax;
    public string ChannelId => "presentation.parallax-layer/v1";
    public int Version => 1;

    public void WriteFullState(RewindStateWriter writer)
    {
        writer.WriteBool(hasCapturedState);
        writer.WriteBool(hasActivatedParallax);
        writer.WriteSingle(activationCameraDeltaX);
    }

    public void ApplyFullState(ref RewindStateReader reader)
    {
        hasCapturedState = reader.ReadBool();
        hasActivatedParallax = reader.ReadBool();
        activationCameraDeltaX = reader.ReadSingle();
    }
    public float ActivationCameraDeltaX => activationCameraDeltaX;

    private void Awake()
    {
        RewindFrameworkChannelBootstrap.EnsureTransformChannel(gameObject);
    }

    private void OnValidate()
    {
        parallaxFactor = Mathf.Max(0f, parallaxFactor);
        activationBuffer = Mathf.Max(0f, activationBuffer);
    }

    public void CaptureInitialState()
    {
        initialLocalPosition = transform.localPosition;
        hasCapturedState = true;
        hasActivatedParallax = activationMode == ParallaxActivationMode.Immediate;
        activationCameraDeltaX = 0f;
    }

    public void Apply(float cameraDeltaX, Camera targetCamera)
    {
        if (!hasCapturedState)
        {
            CaptureInitialState();
        }

        var nextLocalPosition = GetBaseLocalPosition();
        if (layerEnabled && activationMode == ParallaxActivationMode.ActivateNearViewport)
        {
            if (!hasActivatedParallax)
            {
                transform.localPosition = nextLocalPosition;
                if (!IsWithinActivationRange(targetCamera))
                {
                    return;
                }

                hasActivatedParallax = true;
                activationCameraDeltaX = cameraDeltaX;
            }

            nextLocalPosition.x += (cameraDeltaX - activationCameraDeltaX) * parallaxFactor;
        }
        else if (layerEnabled)
        {
            nextLocalPosition.x += cameraDeltaX * parallaxFactor;
        }

        transform.localPosition = nextLocalPosition;
    }

    private Vector3 GetBaseLocalPosition()
    {
        var baseLocalPosition = initialLocalPosition;
        baseLocalPosition.x += startOffsetX;
        return baseLocalPosition;
    }

    private bool IsWithinActivationRange(Camera targetCamera)
    {
        if (targetCamera == null)
        {
            return false;
        }

        var layerBounds = GetWorldBounds();
        var halfViewWidth = targetCamera.orthographic
            ? targetCamera.orthographicSize * targetCamera.aspect
            : 0f;
        var activationMinX = targetCamera.transform.position.x - halfViewWidth - activationBuffer;
        var activationMaxX = targetCamera.transform.position.x + halfViewWidth + activationBuffer;
        return layerBounds.max.x >= activationMinX && layerBounds.min.x <= activationMaxX;
    }

    private Bounds GetWorldBounds()
    {
        var renderers = GetComponentsInChildren<Renderer>(true);
        var hasBounds = false;
        var worldBounds = new Bounds(transform.position, Vector3.zero);
        for (var i = 0; i < renderers.Length; i++)
        {
            var renderer = renderers[i];
            if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy)
            {
                continue;
            }

            if (!hasBounds)
            {
                worldBounds = renderer.bounds;
                hasBounds = true;
                continue;
            }

            worldBounds.Encapsulate(renderer.bounds.min);
            worldBounds.Encapsulate(renderer.bounds.max);
        }

        return worldBounds;
    }
}
