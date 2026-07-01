using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(Animator))]
public sealed class RewindableAnimator : MonoBehaviour, IRewindable
{
    private struct ParameterSnapshot
    {
        public int Hash;
        public AnimatorControllerParameterType Type;
        public float FloatValue;
        public int IntValue;
        public bool BoolValue;
    }

    private struct Snapshot
    {
        public int StateHash;
        public float NormalizedTime;
        public float Speed;
        public ParameterSnapshot[] Parameters;
    }

    [SerializeField] private Animator animator;
    [SerializeField] private SpriteRenderer controlledRenderer;
    [SerializeField, Min(0f)] private float playbackSpeed = 1f;
    [SerializeField, Min(0)] private int layerIndex;

    private RewindBuffer<Snapshot> buffer;
    private bool referencesInitialized;
    private bool registeredWithManager;

    private void Awake()
    {
        EnsureReferences();
        TryInitializeRewind();
        ApplyRuntimePlaybackState();
    }

    private void OnEnable()
    {
        EnsureReferences();
        TryInitializeRewind();
        ApplyRuntimePlaybackState();
    }

    private void OnDisable()
    {
        if (registeredWithManager && TimeRewindManager.Instance != null)
        {
            TimeRewindManager.Instance.Unregister(this);
        }

        registeredWithManager = false;
    }

    private void OnValidate()
    {
        playbackSpeed = Mathf.Max(0f, playbackSpeed);
        layerIndex = Mathf.Max(0, layerIndex);
        referencesInitialized = false;
        EnsureReferences();
    }

    private void Update()
    {
        EnsureReferences();
        TryInitializeRewind();
        ApplyRuntimePlaybackState();
    }

    public void CaptureSnapshot()
    {
        EnsureReferences();
        TryInitializeRewind();
        if (buffer == null || animator == null)
        {
            return;
        }

        var stateInfo = animator.GetCurrentAnimatorStateInfo(layerIndex);
        buffer.Push(new Snapshot
        {
            StateHash = stateInfo.fullPathHash,
            NormalizedTime = Mathf.Repeat(stateInfo.normalizedTime, 1f),
            Speed = animator.speed,
            Parameters = CaptureParameters()
        });
    }

    public void StepBackward()
    {
        EnsureReferences();
        if (buffer == null || !buffer.TryStepBackward(out var snapshot))
        {
            return;
        }

        ApplySnapshot(snapshot);
    }

    public void StepForward()
    {
        EnsureReferences();
        if (buffer == null || !buffer.TryStepForward(out var snapshot))
        {
            return;
        }

        ApplySnapshot(snapshot);
    }

    public void OnRewindStart()
    {
        ApplyRuntimePlaybackState();
    }

    public void OnRewindEnd()
    {
        ApplyRuntimePlaybackState();
    }

    private void ApplySnapshot(in Snapshot snapshot)
    {
        if (animator == null)
        {
            return;
        }

        ApplyParameters(snapshot.Parameters);

        if (snapshot.StateHash != 0)
        {
            animator.Play(snapshot.StateHash, layerIndex, snapshot.NormalizedTime);
            animator.Update(0f);
        }

        animator.speed = snapshot.Speed;
        ApplyRuntimePlaybackState();
    }

    private void TryInitializeRewind()
    {
        var manager = TimeRewindManager.Instance;
        if (manager == null)
        {
            return;
        }

        if (!registeredWithManager)
        {
            manager.Register(this);
            registeredWithManager = true;
        }

        if (buffer == null)
        {
            buffer = new RewindBuffer<Snapshot>(manager.BufferCapacity);
        }
    }

    private void EnsureReferences()
    {
        if (referencesInitialized)
        {
            return;
        }

        animator = animator != null ? animator : GetComponent<Animator>();
        controlledRenderer = controlledRenderer != null ? controlledRenderer : GetComponent<SpriteRenderer>();
        referencesInitialized = animator != null;
    }

    private ParameterSnapshot[] CaptureParameters()
    {
        var parameters = animator.parameters;
        if (parameters == null || parameters.Length == 0)
        {
            return System.Array.Empty<ParameterSnapshot>();
        }

        var snapshots = new ParameterSnapshot[parameters.Length];
        for (var i = 0; i < parameters.Length; i++)
        {
            var parameter = parameters[i];
            var snapshot = new ParameterSnapshot
            {
                Hash = parameter.nameHash,
                Type = parameter.type
            };

            switch (parameter.type)
            {
                case AnimatorControllerParameterType.Float:
                    snapshot.FloatValue = animator.GetFloat(parameter.nameHash);
                    break;

                case AnimatorControllerParameterType.Int:
                    snapshot.IntValue = animator.GetInteger(parameter.nameHash);
                    break;

                case AnimatorControllerParameterType.Bool:
                    snapshot.BoolValue = animator.GetBool(parameter.nameHash);
                    break;
            }

            snapshots[i] = snapshot;
        }

        return snapshots;
    }

    private void ApplyParameters(ParameterSnapshot[] parameterSnapshots)
    {
        if (parameterSnapshots == null)
        {
            return;
        }

        for (var i = 0; i < parameterSnapshots.Length; i++)
        {
            var snapshot = parameterSnapshots[i];
            switch (snapshot.Type)
            {
                case AnimatorControllerParameterType.Float:
                    animator.SetFloat(snapshot.Hash, snapshot.FloatValue);
                    break;

                case AnimatorControllerParameterType.Int:
                    animator.SetInteger(snapshot.Hash, snapshot.IntValue);
                    break;

                case AnimatorControllerParameterType.Bool:
                    animator.SetBool(snapshot.Hash, snapshot.BoolValue);
                    break;
            }
        }
    }

    private void ApplyRuntimePlaybackState()
    {
        if (animator == null)
        {
            return;
        }

        if (controlledRenderer != null && !controlledRenderer.enabled)
        {
            animator.speed = 0f;
            return;
        }

        var manager = TimeRewindManager.Instance;
        if (manager != null && !manager.ShouldAdvanceWorldSimulation(this))
        {
            animator.speed = 0f;
            return;
        }

        animator.speed = playbackSpeed;
    }
}
