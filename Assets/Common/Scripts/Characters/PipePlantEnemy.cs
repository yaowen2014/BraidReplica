using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody2D), typeof(Collider2D), typeof(DeadlySurface))]
public sealed class PipePlantEnemy : MonoBehaviour, IRewindable
{
    private enum Phase
    {
        HiddenWait = 0,
        Emerging = 1,
        ExposedWait = 2,
        Retracting = 3
    }

    private struct Snapshot
    {
        public Phase CurrentPhase;
        public float PhaseElapsed;
        public Vector3 PlantLocalPosition;
        public bool RendererEnabled;
        public bool KillZoneEnabled;
    }

    private sealed class SnapshotCodec : IRewindStateCodec<Snapshot>
    {
        public string CodecId => "pipe-plant-enemy/v1"; public int Version => 1; public int KeyframeInterval => 300;
        public bool StatesEqual(in Snapshot a,in Snapshot b)=>a.CurrentPhase==b.CurrentPhase&&a.PhaseElapsed==b.PhaseElapsed&&a.PlantLocalPosition==b.PlantLocalPosition&&a.RendererEnabled==b.RendererEnabled&&a.KillZoneEnabled==b.KillZoneEnabled;
        public void WriteKeyframe(in Snapshot a,in Snapshot b,RewindStateWriter w){Write(in a,w);Write(in b,w);} public void WriteDifference(in Snapshot a,in Snapshot b,RewindStateWriter w)=>WriteKeyframe(in a,in b,w);
        public void ApplyKeyframe(ref Snapshot s,ref RewindStateReader r,bool forward){var a=Read(ref r);var b=Read(ref r);s=forward?b:a;} public void ApplyDifference(ref Snapshot s,ref RewindStateReader r,bool forward)=>ApplyKeyframe(ref s,ref r,forward);
        private static void Write(in Snapshot s,RewindStateWriter w){w.WriteInt32((int)s.CurrentPhase);w.WriteSingle(s.PhaseElapsed);w.WriteVector3(s.PlantLocalPosition);w.WriteBool(s.RendererEnabled);w.WriteBool(s.KillZoneEnabled);} private static Snapshot Read(ref RewindStateReader r)=>new(){CurrentPhase=(Phase)r.ReadInt32(),PhaseElapsed=r.ReadSingle(),PlantLocalPosition=r.ReadVector3(),RendererEnabled=r.ReadBool(),KillZoneEnabled=r.ReadBool()};
    }

    private static readonly int HiddenStateHash = Animator.StringToHash("Base Layer.Hidden");
    private static readonly int EmergeStateHash = Animator.StringToHash("Base Layer.Emerge");
    private static readonly int ExposedStateHash = Animator.StringToHash("Base Layer.Exposed");

    [SerializeField, Min(0f)] private float hiddenDuration = 1.4f;
    [SerializeField, Min(0.01f)] private float emergeSpeed = 1.75f;
    [SerializeField, Min(1)] private int emergeAnimationLoops = 3;
    [SerializeField, Min(0f)] private float exposedDuration = 1f;
    [SerializeField, Min(0.01f)] private float retractSpeed = 1.75f;
    [SerializeField, Min(0f)] private float exposedHeight = 0.9f;
    [SerializeField, Min(0f)] private float startPhaseOffset;
    [SerializeField] private Transform plantRoot;
    [SerializeField] private SpriteRenderer plantRenderer;
    [SerializeField] private Animator plantAnimator;
    [SerializeField] private Collider2D killZone;

    private RewindStateTimeline<Snapshot> history;
    private Vector3 hiddenLocalPosition;
    private Vector3 exposedLocalPosition;
    private Phase currentPhase;
    private float phaseElapsed;
    private bool referencesResolved;
    private bool phaseOffsetApplied;

    private void Awake()
    {
        ResolveReferences();
        CacheMovementAnchors();
        ApplyInitialPhaseOffsetIfNeeded();
        EnsureBuffer();
        SyncPresentation();
    }

    private void OnEnable()
    {
        ResolveReferences();
        CacheMovementAnchors();
        ApplyInitialPhaseOffsetIfNeeded();
        SyncPresentation();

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

    private void Reset()
    {
        ResolveReferences();
        CacheMovementAnchors();
        currentPhase = Phase.HiddenWait;
        phaseElapsed = 0f;
        phaseOffsetApplied = false;
        SyncPresentation();
    }

    private void OnValidate()
    {
        referencesResolved = false;
        ResolveReferences();
        CacheMovementAnchors();

        if (!Application.isPlaying)
        {
            currentPhase = Phase.HiddenWait;
            phaseElapsed = 0f;
            phaseOffsetApplied = false;
            SyncPresentation();
        }
    }

    private void Update()
    {
        var manager = TimeRewindManager.Instance;
        if (manager != null && !manager.ShouldAdvanceWorldSimulation(this))
        {
            return;
        }

        Advance(Time.deltaTime);
    }

    public void CaptureSnapshot()
    {
        EnsureBuffer();
        if (history == null)
        {
            return;
        }

        history.Capture(CreateSnapshot());
    }

    public void StepBackward()
    {
        var snapshot=CreateSnapshot();
        if (history == null || !history.Restore(true,ref snapshot))
        {
            return;
        }

        ApplySnapshot(snapshot);
    }

    public void StepForward()
    {
        var snapshot=CreateSnapshot();
        if (history == null || !history.Restore(false,ref snapshot))
        {
            return;
        }

        ApplySnapshot(snapshot);
    }

    public void OnRewindStart()
    {
        history?.BeginRestore(TimeRewindManager.Instance != null ? TimeRewindManager.Instance.CurrentTimelineFrameId : -1);
    }

    public void OnRewindEnd()
    {
        SyncPresentation();
    }

    private void Advance(float deltaTime)
    {
        if (deltaTime <= 0f)
        {
            SyncPresentation();
            return;
        }

        var remaining = deltaTime;
        var guard = 0;
        while (remaining > 0f && guard++ < 16)
        {
            var duration = GetCurrentPhaseDuration();
            if (duration <= 0.0001f)
            {
                TransitionToNextPhase();
                continue;
            }

            var timeRemainingInPhase = duration - phaseElapsed;
            if (timeRemainingInPhase <= 0.0001f)
            {
                TransitionToNextPhase();
                continue;
            }

            var step = Mathf.Min(remaining, timeRemainingInPhase);
            phaseElapsed += step;
            remaining -= step;

            if (phaseElapsed >= duration - 0.0001f)
            {
                phaseElapsed = duration;
                TransitionToNextPhase();
            }
        }

        SyncPresentation();
    }

    private void ApplySnapshot(in Snapshot snapshot)
    {
        ResolveReferences();

        currentPhase = snapshot.CurrentPhase;
        phaseElapsed = snapshot.PhaseElapsed;

        if (plantRoot != null)
        {
            plantRoot.localPosition = snapshot.PlantLocalPosition;
        }

        if (plantRenderer != null)
        {
            plantRenderer.enabled = snapshot.RendererEnabled;
        }

        if (killZone != null)
        {
            killZone.enabled = snapshot.KillZoneEnabled;
        }

        SyncAnimationSample();
    }

    private void ResolveReferences()
    {
        if (referencesResolved)
        {
            return;
        }

        if (plantRoot == null)
        {
            var found = transform.Find("PlantRoot");
            if (found != null)
            {
                plantRoot = found;
            }
        }

        if (plantRenderer == null && plantRoot != null)
        {
            plantRenderer = plantRoot.GetComponentInChildren<SpriteRenderer>(true);
        }

        if (plantAnimator == null)
        {
            if (plantRenderer != null)
            {
                plantAnimator = plantRenderer.GetComponent<Animator>();
            }
            else if (plantRoot != null)
            {
                plantAnimator = plantRoot.GetComponentInChildren<Animator>(true);
            }
        }

        if (killZone == null)
        {
            var found = transform.Find("PlantRoot/KillZone");
            if (found != null)
            {
                killZone = found.GetComponent<Collider2D>();
            }
        }

        referencesResolved = true;
    }

    private void CacheMovementAnchors()
    {
        if (plantRoot == null)
        {
            return;
        }

        hiddenLocalPosition = plantRoot.localPosition;
        exposedLocalPosition = hiddenLocalPosition + Vector3.up * exposedHeight;
    }

    private void ApplyInitialPhaseOffsetIfNeeded()
    {
        if (!Application.isPlaying || phaseOffsetApplied)
        {
            return;
        }

        currentPhase = Phase.HiddenWait;
        phaseElapsed = 0f;
        phaseOffsetApplied = true;

        var cycleDuration = hiddenDuration + exposedDuration + GetEmergeDuration() + GetRetractDuration();
        if (cycleDuration <= 0.0001f || startPhaseOffset <= 0f)
        {
            return;
        }

        var offset = Mathf.Repeat(startPhaseOffset, cycleDuration);
        if (offset > 0f)
        {
            Advance(offset);
        }
    }

    private void SyncPresentation()
    {
        ResolveReferences();
        if (plantRoot == null || plantRenderer == null || killZone == null)
        {
            return;
        }

        switch (currentPhase)
        {
            case Phase.HiddenWait:
                plantRoot.localPosition = hiddenLocalPosition;
                plantRenderer.enabled = false;
                killZone.enabled = false;
                break;

            case Phase.Emerging:
            {
                var progress = NormalizePhaseProgress(GetEmergeDuration());
                plantRoot.localPosition = Vector3.LerpUnclamped(hiddenLocalPosition, exposedLocalPosition, progress);
                plantRenderer.enabled = true;
                killZone.enabled = true;
                break;
            }

            case Phase.ExposedWait:
                plantRoot.localPosition = exposedLocalPosition;
                plantRenderer.enabled = true;
                killZone.enabled = true;
                break;

            case Phase.Retracting:
            {
                var progress = NormalizePhaseProgress(GetRetractDuration());
                plantRoot.localPosition = Vector3.LerpUnclamped(exposedLocalPosition, hiddenLocalPosition, progress);
                plantRenderer.enabled = true;
                killZone.enabled = true;
                break;
            }
        }

        SyncAnimationSample();
    }

    private float GetCurrentPhaseDuration()
    {
        return currentPhase switch
        {
            Phase.HiddenWait => hiddenDuration,
            Phase.Emerging => GetEmergeDuration(),
            Phase.ExposedWait => exposedDuration,
            Phase.Retracting => GetRetractDuration(),
            _ => 0f
        };
    }

    private float GetEmergeDuration()
    {
        return emergeSpeed <= 0.0001f ? 0f : exposedHeight / emergeSpeed;
    }

    private float GetRetractDuration()
    {
        return retractSpeed <= 0.0001f ? 0f : exposedHeight / retractSpeed;
    }

    private float NormalizePhaseProgress(float duration)
    {
        if (duration <= 0.0001f)
        {
            return 1f;
        }

        return Mathf.Clamp01(phaseElapsed / duration);
    }

    private void TransitionToNextPhase()
    {
        currentPhase = currentPhase switch
        {
            Phase.HiddenWait => Phase.Emerging,
            Phase.Emerging => Phase.ExposedWait,
            Phase.ExposedWait => Phase.Retracting,
            Phase.Retracting => Phase.HiddenWait,
            _ => Phase.HiddenWait
        };

        phaseElapsed = 0f;
    }

    private void SyncAnimationSample()
    {
        if (plantAnimator == null)
        {
            return;
        }

        plantAnimator.speed = 0f;

        switch (currentPhase)
        {
            case Phase.HiddenWait:
                plantAnimator.Play(HiddenStateHash, 0, 0f);
                break;

            case Phase.Emerging:
                plantAnimator.Play(EmergeStateHash, 0, GetEmergeAnimationNormalizedTime());
                break;

            case Phase.ExposedWait:
            case Phase.Retracting:
                plantAnimator.Play(ExposedStateHash, 0, 0f);
                break;
        }

        plantAnimator.Update(0f);
    }

    private Snapshot CreateSnapshot()=>new(){CurrentPhase=currentPhase,PhaseElapsed=phaseElapsed,PlantLocalPosition=plantRoot!=null?plantRoot.localPosition:Vector3.zero,RendererEnabled=plantRenderer!=null&&plantRenderer.enabled,KillZoneEnabled=killZone!=null&&killZone.enabled};

    private void EnsureBuffer()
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

    private float GetEmergeAnimationNormalizedTime()
    {
        return NormalizePhaseProgress(GetEmergeDuration()) * Mathf.Max(1, emergeAnimationLoops);
    }
}
