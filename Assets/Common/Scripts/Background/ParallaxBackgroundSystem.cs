using UnityEngine;

[DefaultExecutionOrder(1000)]
[DisallowMultipleComponent]
public sealed class ParallaxBackgroundSystem : MonoBehaviour
{
    [SerializeField] private Camera targetCamera;
    [SerializeField] private bool autoFindChildLayers = true;
    [SerializeField] private ParallaxLayer[] layers = System.Array.Empty<ParallaxLayer>();

    private float cameraStartX;
    private bool hasCapturedState;

    private void Reset()
    {
        RefreshLayersFromChildren();
    }

    private void OnEnable()
    {
        hasCapturedState = false;
    }

    private void OnValidate()
    {
        if (autoFindChildLayers)
        {
            RefreshLayersFromChildren();
        }
    }

    private void LateUpdate()
    {
        // During rewind, the manager restores ParallaxLayer's transform and business
        // state channels. Re-applying viewport logic here would overwrite that frame.
        if (TimeRewindManager.Instance != null && TimeRewindManager.Instance.IsRewinding)
        {
            return;
        }

        if (!TryResolveCamera())
        {
            return;
        }

        EnsureLayers();
        if (layers.Length == 0)
        {
            return;
        }

        if (!hasCapturedState)
        {
            cameraStartX = targetCamera.transform.position.x;
            for (var i = 0; i < layers.Length; i++)
            {
                if (layers[i] != null)
                {
                    layers[i].CaptureInitialState();
                }
            }

            hasCapturedState = true;
            return;
        }

        var cameraDeltaX = targetCamera.transform.position.x - cameraStartX;
        for (var i = 0; i < layers.Length; i++)
        {
            if (layers[i] != null)
            {
                layers[i].Apply(cameraDeltaX, targetCamera);
            }
        }
    }

    [ContextMenu("Refresh Layers From Children")]
    public void RefreshLayersFromChildren()
    {
        layers = GetComponentsInChildren<ParallaxLayer>(true);
    }

    private void EnsureLayers()
    {
        if (!autoFindChildLayers || layers.Length > 0)
        {
            return;
        }

        RefreshLayersFromChildren();
    }

    private bool TryResolveCamera()
    {
        if (targetCamera != null)
        {
            return true;
        }

        targetCamera = Camera.main;
        return targetCamera != null;
    }
}
