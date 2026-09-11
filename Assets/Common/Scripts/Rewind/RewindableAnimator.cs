using System;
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

    private sealed class SnapshotCodec : IRewindStateCodec<Snapshot>
    {
        private const byte StateMask = 1;
        private const byte SpeedMask = 2;
        private const byte ParametersMask = 4;

        private ParameterSnapshot[] keyframeScratch = Array.Empty<ParameterSnapshot>();

        public string CodecId => "animator/v1";
        public int Version => 1;
        public int KeyframeInterval => 300;

        public bool StatesEqual(in Snapshot before, in Snapshot after)
        {
            return before.StateHash == after.StateHash &&
                before.NormalizedTime == after.NormalizedTime &&
                before.Speed == after.Speed &&
                ParametersEqual(before.Parameters, after.Parameters);
        }

        public void WriteKeyframe(in Snapshot before, in Snapshot after, RewindStateWriter writer)
        {
            WriteSnapshot(in before, writer);
            WriteSnapshot(in after, writer);
        }

        public void WriteDifference(in Snapshot before, in Snapshot after, RewindStateWriter writer)
        {
            var mask = (byte)0;
            if (before.StateHash != after.StateHash || before.NormalizedTime != after.NormalizedTime) mask |= StateMask;
            if (before.Speed != after.Speed) mask |= SpeedMask;
            if (!ParametersEqual(before.Parameters, after.Parameters)) mask |= ParametersMask;

            writer.WriteByte(mask);
            if ((mask & StateMask) != 0)
            {
                writer.WriteInt32(before.StateHash); writer.WriteSingle(before.NormalizedTime);
                writer.WriteInt32(after.StateHash); writer.WriteSingle(after.NormalizedTime);
            }

            if ((mask & SpeedMask) != 0)
            {
                writer.WriteSingle(before.Speed); writer.WriteSingle(after.Speed);
            }

            if ((mask & ParametersMask) != 0)
            {
                WriteParameters(before.Parameters, writer);
                WriteParameters(after.Parameters, writer);
            }
        }

        public void ApplyKeyframe(ref Snapshot state, ref RewindStateReader reader, bool forward)
        {
            var parameters = state.Parameters ?? Array.Empty<ParameterSnapshot>();
            EnsureScratchLayout(parameters);
            if (forward)
            {
                ReadSnapshot(ref reader, keyframeScratch, out _, out _, out _);
                ReadSnapshot(ref reader, parameters, out state.StateHash, out state.NormalizedTime, out state.Speed);
            }
            else
            {
                ReadSnapshot(ref reader, parameters, out state.StateHash, out state.NormalizedTime, out state.Speed);
                ReadSnapshot(ref reader, keyframeScratch, out _, out _, out _);
            }

            state.Parameters = parameters;
        }

        public void ApplyDifference(ref Snapshot state, ref RewindStateReader reader, bool forward)
        {
            var mask = reader.ReadByte();
            if ((mask & StateMask) != 0)
            {
                var beforeHash = reader.ReadInt32(); var beforeTime = reader.ReadSingle();
                var afterHash = reader.ReadInt32(); var afterTime = reader.ReadSingle();
                state.StateHash = forward ? afterHash : beforeHash;
                state.NormalizedTime = forward ? afterTime : beforeTime;
            }

            if ((mask & SpeedMask) != 0)
            {
                var before = reader.ReadSingle(); var after = reader.ReadSingle();
                state.Speed = forward ? after : before;
            }

            if ((mask & ParametersMask) != 0)
            {
                var parameters = state.Parameters ?? Array.Empty<ParameterSnapshot>();
                EnsureScratchLayout(parameters);
                if (forward)
                {
                    ReadParameters(ref reader, keyframeScratch);
                    ReadParameters(ref reader, parameters);
                }
                else
                {
                    ReadParameters(ref reader, parameters);
                    ReadParameters(ref reader, keyframeScratch);
                }

                state.Parameters = parameters;
            }
        }

        private static void WriteSnapshot(in Snapshot snapshot, RewindStateWriter writer)
        {
            writer.WriteInt32(snapshot.StateHash);
            writer.WriteSingle(snapshot.NormalizedTime);
            writer.WriteSingle(snapshot.Speed);
            WriteParameters(snapshot.Parameters, writer);
        }

        private static void ReadSnapshot(ref RewindStateReader reader, ParameterSnapshot[] parameters, out int stateHash, out float normalizedTime, out float speed)
        {
            stateHash = reader.ReadInt32();
            normalizedTime = reader.ReadSingle();
            speed = reader.ReadSingle();
            ReadParameters(ref reader, parameters);
        }

        private static bool ParametersEqual(ParameterSnapshot[] before, ParameterSnapshot[] after)
        {
            if (ReferenceEquals(before, after)) return true;
            if (before == null || after == null || before.Length != after.Length) return false;

            for (var i = 0; i < before.Length; i++)
            {
                if (!ParameterValueEqual(in before[i], in after[i])) return false;
            }

            return true;
        }

        private static bool ParameterValueEqual(in ParameterSnapshot before, in ParameterSnapshot after)
        {
            if (before.Hash != after.Hash || before.Type != after.Type) return false;
            return before.Type switch
            {
                AnimatorControllerParameterType.Float => before.FloatValue == after.FloatValue,
                AnimatorControllerParameterType.Int => before.IntValue == after.IntValue,
                AnimatorControllerParameterType.Bool => before.BoolValue == after.BoolValue,
                _ => true
            };
        }

        private static void WriteParameters(ParameterSnapshot[] parameters, RewindStateWriter writer)
        {
            parameters ??= Array.Empty<ParameterSnapshot>();
            for (var i = 0; i < parameters.Length; i++)
            {
                var parameter = parameters[i];
                switch (parameter.Type)
                {
                    case AnimatorControllerParameterType.Float: writer.WriteSingle(parameter.FloatValue); break;
                    case AnimatorControllerParameterType.Int: writer.WriteInt32(parameter.IntValue); break;
                    case AnimatorControllerParameterType.Bool: writer.WriteBool(parameter.BoolValue); break;
                }
            }
        }

        private static void ReadParameters(ref RewindStateReader reader, ParameterSnapshot[] parameters)
        {
            parameters ??= Array.Empty<ParameterSnapshot>();
            for (var i = 0; i < parameters.Length; i++)
            {
                var parameter = parameters[i];
                switch (parameter.Type)
                {
                    case AnimatorControllerParameterType.Float: parameter.FloatValue = reader.ReadSingle(); break;
                    case AnimatorControllerParameterType.Int: parameter.IntValue = reader.ReadInt32(); break;
                    case AnimatorControllerParameterType.Bool: parameter.BoolValue = reader.ReadBool(); break;
                }

                parameters[i] = parameter;
            }
        }

        private void EnsureScratchLayout(ParameterSnapshot[] descriptors)
        {
            var count = descriptors.Length;
            if (keyframeScratch.Length != count)
            {
                keyframeScratch = count == 0 ? Array.Empty<ParameterSnapshot>() : new ParameterSnapshot[count];
            }

            for (var i = 0; i < count; i++)
            {
                keyframeScratch[i].Hash = descriptors[i].Hash;
                keyframeScratch[i].Type = descriptors[i].Type;
            }
        }
    }

    [SerializeField] private Animator animator;
    [SerializeField] private SpriteRenderer controlledRenderer;
    [SerializeField, Min(0f)] private float playbackSpeed = 1f;
    [SerializeField, Min(0)] private int layerIndex;

    private RewindStateTimeline<Snapshot> history;
    private ParameterSnapshot[] firstParameterBuffer = Array.Empty<ParameterSnapshot>();
    private ParameterSnapshot[] secondParameterBuffer = Array.Empty<ParameterSnapshot>();
    private RuntimeAnimatorController parameterController;
    private int parameterCount = -1;
    private bool useFirstParameterBuffer = true;
    private bool referencesInitialized;
    private bool registeredWithManager;

    private void Awake()
    {
        EnsureReferences();
        EnsureParameterBuffers();
        TryInitializeRewind();
        ApplyRuntimePlaybackState();
    }

    private void OnEnable()
    {
        EnsureReferences();
        EnsureParameterBuffers();
        TryInitializeRewind();
        ApplyRuntimePlaybackState();
    }

    private void OnDisable()
    {
        if (registeredWithManager && TimeRewindManager.Instance != null) TimeRewindManager.Instance.Unregister(this);
        registeredWithManager = false;
    }

    private void OnValidate()
    {
        playbackSpeed = Mathf.Max(0f, playbackSpeed);
        layerIndex = Mathf.Max(0, layerIndex);
        referencesInitialized = false;
        parameterCount = -1;
        EnsureReferences();
        EnsureParameterBuffers();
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
        EnsureParameterBuffers();
        TryInitializeRewind();
        if (history == null || animator == null) return;

        var parameters = useFirstParameterBuffer ? firstParameterBuffer : secondParameterBuffer;
        CaptureParametersInto(parameters);
        history.Capture(CreateSnapshot(parameters));
        useFirstParameterBuffer = !useFirstParameterBuffer;
    }

    public void StepBackward()
    {
        EnsureReferences();
        var snapshot = CreateSnapshot(useFirstParameterBuffer ? firstParameterBuffer : secondParameterBuffer);
        if (history == null || !history.Restore(stepBackward: true, ref snapshot)) return;
        ApplySnapshot(snapshot);
    }

    public void StepForward()
    {
        EnsureReferences();
        var snapshot = CreateSnapshot(useFirstParameterBuffer ? firstParameterBuffer : secondParameterBuffer);
        if (history == null || !history.Restore(stepBackward: false, ref snapshot)) return;
        ApplySnapshot(snapshot);
    }

    public void OnRewindStart()
    {
        history?.BeginRestore(TimeRewindManager.Instance != null ? TimeRewindManager.Instance.CurrentTimelineFrameId : -1);
        ApplyRuntimePlaybackState();
    }

    public void OnRewindEnd() => ApplyRuntimePlaybackState();

    private Snapshot CreateSnapshot(ParameterSnapshot[] parameters)
    {
        if (animator == null) return new Snapshot { Parameters = parameters };
        var stateInfo = animator.GetCurrentAnimatorStateInfo(layerIndex);
        return new Snapshot
        {
            StateHash = stateInfo.fullPathHash,
            NormalizedTime = Mathf.Repeat(stateInfo.normalizedTime, 1f),
            Speed = animator.speed,
            Parameters = parameters
        };
    }

    private void ApplySnapshot(in Snapshot snapshot)
    {
        if (animator == null) return;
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
        if (manager == null) return;
        if (!registeredWithManager)
        {
            manager.Register(this);
            registeredWithManager = true;
        }

        if (history == null) history = new RewindStateTimeline<Snapshot>(this, manager.HistoryStore, new SnapshotCodec());
    }

    private void EnsureReferences()
    {
        if (referencesInitialized) return;
        animator = animator != null ? animator : GetComponent<Animator>();
        controlledRenderer = controlledRenderer != null ? controlledRenderer : GetComponent<SpriteRenderer>();
        referencesInitialized = animator != null;
    }

    private void EnsureParameterBuffers()
    {
        if (animator == null) return;
        var controller = animator.runtimeAnimatorController;
        var count = animator.parameterCount;
        if (parameterController == controller && parameterCount == count) return;

        var descriptors = animator.parameters;
        firstParameterBuffer = CreateParameterBuffer(descriptors);
        secondParameterBuffer = CreateParameterBuffer(descriptors);
        parameterController = controller;
        parameterCount = count;
        useFirstParameterBuffer = true;
    }

    private static ParameterSnapshot[] CreateParameterBuffer(AnimatorControllerParameter[] descriptors)
    {
        if (descriptors == null || descriptors.Length == 0) return Array.Empty<ParameterSnapshot>();
        var buffer = new ParameterSnapshot[descriptors.Length];
        for (var i = 0; i < descriptors.Length; i++)
        {
            buffer[i].Hash = descriptors[i].nameHash;
            buffer[i].Type = descriptors[i].type;
        }

        return buffer;
    }

    private void CaptureParametersInto(ParameterSnapshot[] parameterSnapshots)
    {
        for (var i = 0; i < parameterSnapshots.Length; i++)
        {
            var snapshot = parameterSnapshots[i];
            switch (snapshot.Type)
            {
                case AnimatorControllerParameterType.Float: snapshot.FloatValue = animator.GetFloat(snapshot.Hash); break;
                case AnimatorControllerParameterType.Int: snapshot.IntValue = animator.GetInteger(snapshot.Hash); break;
                case AnimatorControllerParameterType.Bool: snapshot.BoolValue = animator.GetBool(snapshot.Hash); break;
            }

            parameterSnapshots[i] = snapshot;
        }
    }

    private void ApplyParameters(ParameterSnapshot[] parameterSnapshots)
    {
        if (parameterSnapshots == null) return;
        for (var i = 0; i < parameterSnapshots.Length; i++)
        {
            var snapshot = parameterSnapshots[i];
            switch (snapshot.Type)
            {
                case AnimatorControllerParameterType.Float: animator.SetFloat(snapshot.Hash, snapshot.FloatValue); break;
                case AnimatorControllerParameterType.Int: animator.SetInteger(snapshot.Hash, snapshot.IntValue); break;
                case AnimatorControllerParameterType.Bool: animator.SetBool(snapshot.Hash, snapshot.BoolValue); break;
            }
        }
    }

    private void ApplyRuntimePlaybackState()
    {
        if (animator == null) return;
        if (controlledRenderer != null && !controlledRenderer.enabled)
        {
            animator.speed = 0f;
            return;
        }

        var manager = TimeRewindManager.Instance;
        animator.speed = manager != null && !manager.ShouldAdvanceWorldSimulation(this) ? 0f : playbackSpeed;
    }
}
