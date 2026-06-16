using UnityEngine;

[RequireComponent(typeof(PlayerController))]
public sealed class PlayerKeyState : MonoBehaviour, IRewindable
{
    private const string KeyMarkerName = "KeyMarker";

    private struct Snapshot
    {
        public bool HasRewindableKey;
    }

    [SerializeField] private Vector3 markerLocalPosition = new Vector3(0.45f, 0.35f, 0f);
    [SerializeField] private Vector3 markerLocalScale = new Vector3(0.32f, 0.32f, 1f);
    [SerializeField] private Color markerColor = new Color(1f, 0.84f, 0.2f, 1f);
    [SerializeField] private float markerScaleFactor = 0.75f;

    private RewindBuffer<Snapshot> buffer;
    private SpriteRenderer markerRenderer;
    private bool hasRewindableKey;
    private bool hasIgnoreTimeRewindKey;

    public bool HasKey => hasRewindableKey || hasIgnoreTimeRewindKey;

    private void Awake()
    {
        EnsureMarker();
        EnsureBuffer();
        ApplyVisuals();
    }

    private void OnEnable()
    {
        var manager = TimeRewindManager.Instance;
        if (manager != null)
        {
            manager.Register(this);
            EnsureBuffer();
        }
    }

    private void OnDisable()
    {
        if (TimeRewindManager.Instance != null)
        {
            TimeRewindManager.Instance.Unregister(this);
        }
    }

    public bool TryAcquireKey(bool ignoreTimeRewind)
    {
        if (HasKey)
        {
            return false;
        }

        if (ignoreTimeRewind)
        {
            hasIgnoreTimeRewindKey = true;
            hasRewindableKey = false;
        }
        else
        {
            hasRewindableKey = true;
        }

        ApplyVisuals();
        return true;
    }

    public bool ConsumeKey()
    {
        if (hasIgnoreTimeRewindKey)
        {
            hasIgnoreTimeRewindKey = false;
            hasRewindableKey = false;
            ApplyVisuals();
            return true;
        }

        if (!hasRewindableKey)
        {
            return false;
        }

        hasRewindableKey = false;
        ApplyVisuals();
        return true;
    }

    public void CaptureSnapshot()
    {
        EnsureBuffer();
        if (buffer == null)
        {
            return;
        }

        var snapshot = new Snapshot
        {
            HasRewindableKey = hasRewindableKey
        };
        buffer.Push(in snapshot);
    }

    public void StepBackward()
    {
        if (buffer == null || !buffer.TryStepBackward(out var snapshot))
        {
            return;
        }

        ApplySnapshot(snapshot);
    }

    public void StepForward()
    {
        if (buffer == null || !buffer.TryStepForward(out var snapshot))
        {
            return;
        }

        ApplySnapshot(snapshot);
    }

    private void ApplySnapshot(in Snapshot snapshot)
    {
        hasRewindableKey = hasIgnoreTimeRewindKey ? false : snapshot.HasRewindableKey;
        ApplyVisuals();
    }

    public void OnRewindStart()
    {
    }

    public void OnRewindEnd()
    {
    }

    private void EnsureMarker()
    {
        if (markerRenderer != null)
        {
            return;
        }

        var marker = transform.Find(KeyMarkerName);
        if (marker == null)
        {
            var markerObject = new GameObject(KeyMarkerName);
            marker = markerObject.transform;
            marker.SetParent(transform, false);
        }

        marker.localPosition = markerLocalPosition;
        marker.localRotation = Quaternion.identity;
        marker.localScale = markerLocalScale;

        markerRenderer = marker.GetComponent<SpriteRenderer>();
        if (markerRenderer == null)
        {
            markerRenderer = marker.gameObject.AddComponent<SpriteRenderer>();
        }

        markerRenderer.sprite = GetDefaultSprite();
        markerRenderer.color = markerColor;
        markerRenderer.sortingOrder = 1;
        TrySyncMarkerAppearanceFromSceneKey();
    }

    private void ApplyVisuals()
    {
        if (markerRenderer != null)
        {
            markerRenderer.enabled = HasKey;
        }
    }

    private void EnsureBuffer()
    {
        if (buffer != null)
        {
            return;
        }

        var manager = TimeRewindManager.Instance;
        if (manager != null)
        {
            buffer = new RewindBuffer<Snapshot>(manager.BufferCapacity);
        }
    }

    private static Sprite GetDefaultSprite()
    {
        return Sprite.Create(
            Texture2D.whiteTexture,
            new Rect(0f, 0f, Texture2D.whiteTexture.width, Texture2D.whiteTexture.height),
            new Vector2(0.5f, 0.5f),
            100f);
    }

    private void TrySyncMarkerAppearanceFromSceneKey()
    {
        var keyPickup = FindFirstObjectByType<KeyPickup>();
        if (keyPickup == null)
        {
            return;
        }

        var keyRenderer = keyPickup.GetComponent<SpriteRenderer>();
        if (keyRenderer != null)
        {
            if (keyRenderer.sprite != null)
            {
                markerRenderer.sprite = keyRenderer.sprite;
            }

            markerRenderer.color = keyRenderer.color;
            markerRenderer.sortingOrder = keyRenderer.sortingOrder + 1;
        }

        var sourceScale = keyPickup.transform.localScale;
        markerRenderer.transform.localScale = new Vector3(
            sourceScale.x * markerScaleFactor,
            sourceScale.y * markerScaleFactor,
            1f);
    }
}
