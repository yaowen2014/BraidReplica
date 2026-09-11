using UnityEngine;

[RequireComponent(typeof(Collider2D))]
public sealed class KeyDoor : MonoBehaviour, IRewindable
{
    private struct Snapshot
    {
        public bool IsOpen;
        public bool ColliderEnabled;
        public float PanelLocalY;
    }

    private sealed class SnapshotCodec : IRewindStateCodec<Snapshot>
    {
        public string CodecId => "key-door/v1"; public int Version => 1; public int KeyframeInterval => 300;
        public bool StatesEqual(in Snapshot a, in Snapshot b) => a.IsOpen == b.IsOpen && a.ColliderEnabled == b.ColliderEnabled && a.PanelLocalY == b.PanelLocalY;
        public void WriteKeyframe(in Snapshot a, in Snapshot b, RewindStateWriter w) { Write(in a, w); Write(in b, w); }
        public void WriteDifference(in Snapshot a, in Snapshot b, RewindStateWriter w) { byte m = 0; if (a.IsOpen != b.IsOpen) m |= 1; if (a.ColliderEnabled != b.ColliderEnabled) m |= 2; if (a.PanelLocalY != b.PanelLocalY) m |= 4; w.WriteByte(m); if ((m&1)!=0){w.WriteBool(a.IsOpen);w.WriteBool(b.IsOpen);} if ((m&2)!=0){w.WriteBool(a.ColliderEnabled);w.WriteBool(b.ColliderEnabled);} if ((m&4)!=0){w.WriteSingle(a.PanelLocalY);w.WriteSingle(b.PanelLocalY);} }
        public void ApplyKeyframe(ref Snapshot s, ref RewindStateReader r, bool f) { var a=Read(ref r); var b=Read(ref r); s=f?b:a; }
        public void ApplyDifference(ref Snapshot s, ref RewindStateReader r, bool f) { var m=r.ReadByte(); if((m&1)!=0){var a=r.ReadBool();var b=r.ReadBool();s.IsOpen=f?b:a;} if((m&2)!=0){var a=r.ReadBool();var b=r.ReadBool();s.ColliderEnabled=f?b:a;} if((m&4)!=0){var a=r.ReadSingle();var b=r.ReadSingle();s.PanelLocalY=f?b:a;} }
        private static void Write(in Snapshot s, RewindStateWriter w){w.WriteBool(s.IsOpen);w.WriteBool(s.ColliderEnabled);w.WriteSingle(s.PanelLocalY);} private static Snapshot Read(ref RewindStateReader r)=>new(){IsOpen=r.ReadBool(),ColliderEnabled=r.ReadBool(),PanelLocalY=r.ReadSingle()};
    }

    [SerializeField] private Collider2D blockingCollider;
    [SerializeField] private SpriteRenderer borderRenderer;
    [SerializeField] private SpriteRenderer panelRenderer;
    [SerializeField] private UsedKeyDrop usedKeyDropPrefab;
    [SerializeField] [Min(0.01f)] private float openDuration = 0.18f;
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip unlockClip;
    [SerializeField] private AudioClip usedKeyBreakClip;

    private RewindStateTimeline<Snapshot> history;
    private float closedPanelLocalY;
    private float openPanelLocalY;
    private float panelMoveSpeed;
    private UsedKeyDrop usedKeyDropInstance;

    public bool IsOpen { get; private set; }

    private void Awake()
    {
        ResolveReferences();
        CachePanelMotionAnchors();
        ApplyCurrentStateImmediate();
        EnsureHistory();
        EnsureUsedKeyDropInstance();
    }

    private void OnEnable()
    {
        ResolveReferences();
        CachePanelMotionAnchors();
        ApplyCurrentStateImmediate();
        EnsureUsedKeyDropInstance();

        var manager = TimeRewindManager.Instance;
        if (manager != null)
        {
            manager.Register(this);
            EnsureHistory();
        }
    }

    private void Update()
    {
        var manager = TimeRewindManager.Instance;
        if (manager != null && !manager.ShouldAdvanceWorldSimulation(this))
        {
            return;
        }

        AdvancePanelTowardsTarget();
    }

    private void OnDisable()
    {
        if (TimeRewindManager.Instance != null)
        {
            TimeRewindManager.Instance.Unregister(this);
        }
    }

    private void OnDestroy()
    {
        if (usedKeyDropInstance == null)
        {
            return;
        }

        if (Application.isPlaying)
        {
            Destroy(usedKeyDropInstance.gameObject);
        }
        else
        {
            DestroyImmediate(usedKeyDropInstance.gameObject);
        }
    }

    private void Reset()
    {
        ResolveReferences();
        CachePanelMotionAnchors();
        ApplyCurrentStateImmediate();
    }

    private void OnValidate()
    {
        ResolveReferences();
        CachePanelMotionAnchors();
        ApplyCurrentStateImmediate();
    }

    private void OnCollisionEnter2D(Collision2D collision)
    {
        TryOpen(collision.gameObject, collision.rigidbody);
    }

    private void OnCollisionStay2D(Collision2D collision)
    {
        TryOpen(collision.gameObject, collision.rigidbody);
    }

    public void CaptureSnapshot()
    {
        EnsureHistory();
        if (history == null)
        {
            return;
        }

        var snapshot = new Snapshot
        {
            IsOpen = IsOpen,
            ColliderEnabled = blockingCollider != null && blockingCollider.enabled,
            PanelLocalY = panelRenderer != null ? panelRenderer.transform.localPosition.y : 0f
        };
        history.Capture(snapshot);
    }

    public void StepBackward()
    {
        var snapshot = CreateSnapshot();
        if (history == null || !history.Restore(true, ref snapshot))
        {
            return;
        }

        ApplySnapshot(snapshot);
    }

    public void StepForward()
    {
        var snapshot = CreateSnapshot();
        if (history == null || !history.Restore(false, ref snapshot))
        {
            return;
        }

        ApplySnapshot(snapshot);
    }

    private void ApplySnapshot(in Snapshot snapshot)
    {
        IsOpen = snapshot.IsOpen;

        if (blockingCollider != null)
        {
            blockingCollider.enabled = snapshot.ColliderEnabled;
        }

        SetPanelLocalY(snapshot.PanelLocalY);
    }

    public void OnRewindStart()
    {
        history?.BeginRestore(TimeRewindManager.Instance != null ? TimeRewindManager.Instance.CurrentTimelineFrameId : -1);
    }

    public void OnRewindEnd()
    {
    }

    private void TryOpen(GameObject other, Rigidbody2D otherBody)
    {
        var manager = TimeRewindManager.Instance;
        if ((manager != null && !manager.ShouldAdvanceWorldSimulation(this)) || IsOpen)
        {
            return;
        }

        var keyState = ResolvePlayerKeyState(other, otherBody);
        if (keyState == null || !keyState.TryConsumeKey(out var consumedIgnoreTimeRewind))
        {
            return;
        }

        IsOpen = true;
        PlayDoorClip(unlockClip);

        if (blockingCollider != null)
        {
            blockingCollider.enabled = false;
        }

        SpawnUsedKeyDrop(
            keyState.transform.position,
            ResolveCharacterCollider(other, otherBody, keyState),
            consumedIgnoreTimeRewind);
    }

    private static PlayerKeyState ResolvePlayerKeyState(GameObject other, Rigidbody2D otherBody)
    {
        if (other == null)
        {
            return null;
        }

        var keyState = other.GetComponent<PlayerKeyState>();
        if (keyState != null)
        {
            return keyState;
        }

        if (otherBody != null)
        {
            keyState = otherBody.GetComponent<PlayerKeyState>();
            if (keyState != null)
            {
                return keyState;
            }
        }

        return other.GetComponentInParent<PlayerKeyState>();
    }

    private Snapshot CreateSnapshot() => new(){ IsOpen=IsOpen, ColliderEnabled=blockingCollider!=null&&blockingCollider.enabled, PanelLocalY=panelRenderer!=null?panelRenderer.transform.localPosition.y:0f };

    private void EnsureHistory()
    {
        if (history != null)
        {
            return;
        }

        var manager = TimeRewindManager.Instance;
        if (manager != null)
        {
            history = new RewindStateTimeline<Snapshot>(this, manager.HistoryStore, new SnapshotCodec());
        }
    }

    private void EnsureUsedKeyDropInstance()
    {
        if (!Application.isPlaying || usedKeyDropPrefab == null || usedKeyDropInstance != null)
        {
            return;
        }

        usedKeyDropInstance = Instantiate(usedKeyDropPrefab);
        usedKeyDropInstance.name = $"{name}_UsedKey";
        usedKeyDropInstance.HideImmediate();
    }

    private static Collider2D ResolveCharacterCollider(GameObject other, Rigidbody2D otherBody, PlayerKeyState keyState)
    {
        if (other != null)
        {
            var collider = other.GetComponent<Collider2D>();
            if (collider != null)
            {
                return collider;
            }
        }

        if (otherBody != null)
        {
            var collider = otherBody.GetComponent<Collider2D>();
            if (collider != null)
            {
                return collider;
            }
        }

        return keyState != null ? keyState.GetComponent<Collider2D>() : null;
    }

    private void SpawnUsedKeyDrop(
        Vector3 worldPosition,
        Collider2D sourceCharacterCollider,
        bool shouldIgnoreTimeRewind)
    {
        EnsureUsedKeyDropInstance();
        if (usedKeyDropInstance == null || usedKeyDropInstance.IsDropped)
        {
            return;
        }

        IgnoreTimeRewindInheritanceUtility.ApplyIfNeeded(shouldIgnoreTimeRewind, usedKeyDropInstance.gameObject);
        PlayDoorClip(usedKeyBreakClip);
        usedKeyDropInstance.DropAt(worldPosition, sourceCharacterCollider);
    }

    private void ResolveReferences()
    {
        if (blockingCollider == null)
        {
            blockingCollider = GetComponent<Collider2D>();
        }

        if (borderRenderer == null)
        {
            var border = transform.Find("Border");
            if (border != null)
            {
                borderRenderer = border.GetComponent<SpriteRenderer>();
            }
        }

        if (panelRenderer == null)
        {
            var panel = transform.Find("Panel");
            if (panel != null)
            {
                panelRenderer = panel.GetComponent<SpriteRenderer>();
            }
        }

        if (audioSource == null)
        {
            audioSource = GetComponent<AudioSource>();
            if (audioSource == null && Application.isPlaying)
            {
                audioSource = gameObject.AddComponent<AudioSource>();
            }
        }

        if (audioSource != null)
        {
            audioSource.playOnAwake = false;
            audioSource.loop = false;
            SpatialSfxAudio.Apply(audioSource);
        }
    }

    private void PlayDoorClip(AudioClip clip)
    {
        if (audioSource == null || clip == null)
        {
            return;
        }

        audioSource.PlayOneShot(clip);
    }

    private void CachePanelMotionAnchors()
    {
        if (panelRenderer == null)
        {
            closedPanelLocalY = 0f;
            openPanelLocalY = 0f;
            panelMoveSpeed = 0f;
            return;
        }

        closedPanelLocalY = panelRenderer.transform.localPosition.y;
        openPanelLocalY = closedPanelLocalY;
        if (borderRenderer != null)
        {
            var panelPosition = panelRenderer.transform.position;
            var targetWorldY = borderRenderer.bounds.center.y - borderRenderer.bounds.extents.y - panelRenderer.bounds.extents.y;
            var targetLocalPosition = transform.InverseTransformPoint(new Vector3(panelPosition.x, targetWorldY, panelPosition.z));
            openPanelLocalY = targetLocalPosition.y;
        }

        var travelDistance = Mathf.Abs(openPanelLocalY - closedPanelLocalY);
        panelMoveSpeed = travelDistance <= Mathf.Epsilon ? 0f : travelDistance / Mathf.Max(0.01f, openDuration);
    }

    private void ApplyCurrentStateImmediate()
    {
        if (blockingCollider != null)
        {
            blockingCollider.enabled = !IsOpen;
        }

        SetPanelLocalY(IsOpen ? openPanelLocalY : closedPanelLocalY);
    }

    private void AdvancePanelTowardsTarget()
    {
        if (panelRenderer == null || panelMoveSpeed <= 0f)
        {
            return;
        }

        var panelTransform = panelRenderer.transform;
        var currentLocalPosition = panelTransform.localPosition;
        var targetLocalY = IsOpen ? openPanelLocalY : closedPanelLocalY;
        var nextLocalY = Mathf.MoveTowards(currentLocalPosition.y, targetLocalY, panelMoveSpeed * Time.deltaTime);
        if (Mathf.Approximately(currentLocalPosition.y, nextLocalY))
        {
            return;
        }

        currentLocalPosition.y = nextLocalY;
        panelTransform.localPosition = currentLocalPosition;
    }

    private void SetPanelLocalY(float localY)
    {
        if (panelRenderer == null)
        {
            return;
        }

        var panelTransform = panelRenderer.transform;
        var localPosition = panelTransform.localPosition;
        localPosition.y = localY;
        panelTransform.localPosition = localPosition;
    }
}
