using System;

/// <summary>
/// Compact, allocation-free payload writer used by centralized rewind codecs.
/// The history store copies its written range into a payload page.
/// </summary>
public sealed class RewindStateWriter
{
    private byte[] bytes = new byte[64];

    public byte[] Buffer => bytes;
    public int Length { get; private set; }

    public void Reset()
    {
        Length = 0;
    }

    public void WriteByte(byte value)
    {
        EnsureCapacity(1);
        bytes[Length++] = value;
    }

    public void WriteBool(bool value) => WriteByte(value ? (byte)1 : (byte)0);

    public void WriteInt32(int value)
    {
        EnsureCapacity(4);
        bytes[Length++] = (byte)value;
        bytes[Length++] = (byte)(value >> 8);
        bytes[Length++] = (byte)(value >> 16);
        bytes[Length++] = (byte)(value >> 24);
    }

    public void WriteInt64(long value)
    {
        EnsureCapacity(8);
        for (var i = 0; i < 8; i++)
        {
            bytes[Length++] = (byte)(value >> (i * 8));
        }
    }

    public void WriteSingle(float value) => WriteInt32(BitConverter.SingleToInt32Bits(value));

    public void WriteVector2(UnityEngine.Vector2 value)
    {
        WriteSingle(value.x);
        WriteSingle(value.y);
    }

    public void WriteVector3(UnityEngine.Vector3 value)
    {
        WriteSingle(value.x);
        WriteSingle(value.y);
        WriteSingle(value.z);
    }

    public void WriteQuaternion(UnityEngine.Quaternion value)
    {
        WriteSingle(value.x);
        WriteSingle(value.y);
        WriteSingle(value.z);
        WriteSingle(value.w);
    }

    private void EnsureCapacity(int additionalBytes)
    {
        var requiredLength = Length + additionalBytes;
        if (requiredLength <= bytes.Length)
        {
            return;
        }

        var newLength = bytes.Length;
        while (newLength < requiredLength)
        {
            newLength *= 2;
        }

        Array.Resize(ref bytes, newLength);
    }
}

/// <summary>Reader paired with <see cref="RewindStateWriter"/>.</summary>
public struct RewindStateReader
{
    private readonly ArraySegment<byte> payload;
    private int position;

    public RewindStateReader(ArraySegment<byte> payload)
    {
        this.payload = payload;
        position = 0;
    }

    public byte ReadByte()
    {
        EnsureRemaining(1);
        return payload.Array[payload.Offset + position++];
    }

    public bool ReadBool() => ReadByte() != 0;

    public int ReadInt32()
    {
        EnsureRemaining(4);
        var offset = payload.Offset + position;
        position += 4;
        return payload.Array[offset] |
            (payload.Array[offset + 1] << 8) |
            (payload.Array[offset + 2] << 16) |
            (payload.Array[offset + 3] << 24);
    }

    public long ReadInt64()
    {
        EnsureRemaining(8);
        long value = 0;
        for (var i = 0; i < 8; i++)
        {
            value |= (long)payload.Array[payload.Offset + position++] << (i * 8);
        }

        return value;
    }

    public float ReadSingle() => BitConverter.Int32BitsToSingle(ReadInt32());

    public UnityEngine.Vector2 ReadVector2() => new(ReadSingle(), ReadSingle());
    public UnityEngine.Vector3 ReadVector3() => new(ReadSingle(), ReadSingle(), ReadSingle());
    public UnityEngine.Quaternion ReadQuaternion() => new(ReadSingle(), ReadSingle(), ReadSingle(), ReadSingle());

    private void EnsureRemaining(int count)
    {
        if (position > payload.Count - count)
        {
            throw new InvalidOperationException("Rewind state payload ended unexpectedly.");
        }
    }
}

/// <summary>
/// Versioned codec contract. Difference payloads must contain both the value
/// before and after a transition so a rewind step never needs to scan history.
/// </summary>
public interface IRewindStateCodec<T>
{
    string CodecId { get; }
    int Version { get; }
    int KeyframeInterval { get; }
    bool StatesEqual(in T before, in T after);
    void WriteKeyframe(in T before, in T after, RewindStateWriter writer);
    void WriteDifference(in T before, in T after, RewindStateWriter writer);
    void ApplyKeyframe(ref T state, ref RewindStateReader reader, bool forward);
    void ApplyDifference(ref T state, ref RewindStateReader reader, bool forward);
}

/// <summary>
/// Stores a component's keyframes, bidirectional differences and merged runs
/// of unchanged state in <see cref="RewindHistoryStore"/>. It intentionally
/// keeps only the latest value locally; the bounded history belongs to the
/// centralized store.
/// </summary>
public sealed class RewindStateTimeline<T>
{
    private readonly IRewindable owner;
    private readonly RewindHistoryStore store;
    private readonly IRewindStateCodec<T> codec;
    private readonly RewindStateWriter writer = new();
    private T previousState;
    private bool hasPreviousState;
    // This is deliberately separate from the component's live state. A rewind
    // participant is allowed to pause or otherwise mutate its live state in
    // OnRewindStart; fields omitted from a difference record must still retain
    // their historical value while that difference is applied.
    private T restoreState;
    private bool hasRestoreState;
    private bool isInContinuousRun;
    private long lastKeyframeFrameId = -1;
    private long restoreCursorFrameId = -1;

    public RewindStateTimeline(IRewindable owner, RewindHistoryStore store, IRewindStateCodec<T> codec)
    {
        this.owner = owner ?? throw new ArgumentNullException(nameof(owner));
        this.store = store ?? throw new ArgumentNullException(nameof(store));
        this.codec = codec ?? throw new ArgumentNullException(nameof(codec));
        store.SetCodec(owner, codec.CodecId, codec.Version);
    }

    public void Capture(in T state)
    {
        var frameId = RewindTimelineFrameContext.CaptureFrameId;
        if (frameId < 0)
        {
            throw new InvalidOperationException("Central rewind state must be captured with a global timeline FrameId.");
        }

        // Runtime-spawned components run Awake before OnEnable. Their timeline
        // can therefore be constructed just before the manager registers it;
        // bind the codec again here once registration is guaranteed.
        store.SetCodec(owner, codec.CodecId, codec.Version);
        writer.Reset();
        if (!hasPreviousState || frameId - lastKeyframeFrameId >= Math.Max(1, codec.KeyframeInterval))
        {
            var before = hasPreviousState ? previousState : state;
            codec.WriteKeyframe(in before, in state, writer);
            store.WriteState(owner, frameId, RewindHistoryStore.StateRecordKind.Keyframe, writer.Buffer, 0, writer.Length);
            lastKeyframeFrameId = frameId;
            isInContinuousRun = false;
        }
        else if (codec.StatesEqual(in previousState, in state))
        {
            if (!isInContinuousRun)
            {
                // A single marker represents all following unchanged frames until
                // the next change. It has no restore payload beyond this marker.
                writer.WriteByte(0);
                store.WriteState(owner, frameId, RewindHistoryStore.StateRecordKind.Continuous, writer.Buffer, 0, writer.Length);
                isInContinuousRun = true;
            }
        }
        else
        {
            codec.WriteDifference(in previousState, in state, writer);
            store.WriteState(owner, frameId, RewindHistoryStore.StateRecordKind.Difference, writer.Buffer, 0, writer.Length);
            isInContinuousRun = false;
        }

        previousState = state;
        hasPreviousState = true;
        restoreState = state;
        hasRestoreState = true;
        restoreCursorFrameId = frameId;
    }

    public void BeginRestore(long currentFrameId)
    {
        restoreCursorFrameId = currentFrameId;
        if (hasPreviousState)
        {
            restoreState = previousState;
            hasRestoreState = true;
        }
        else
        {
            hasRestoreState = false;
        }
    }

    public bool Restore(bool stepBackward, ref T state)
    {
        var targetFrameId = RewindTimelineFrameContext.RestoreFrameId;
        if (targetFrameId < 0)
        {
            return false;
        }

        if (!hasRestoreState)
        {
            if (!hasPreviousState)
            {
                return false;
            }

            restoreState = previousState;
            hasRestoreState = true;
        }

        var transitionFrameId = stepBackward ? restoreCursorFrameId : targetFrameId;
        if (transitionFrameId >= 0 &&
            store.TryGetStatePayloadAt(owner, transitionFrameId, out var record, out var payload))
        {
            var reader = new RewindStateReader(payload);
            switch (record.Kind)
            {
                case RewindHistoryStore.StateRecordKind.Keyframe:
                    codec.ApplyKeyframe(ref restoreState, ref reader, !stepBackward);
                    break;
                case RewindHistoryStore.StateRecordKind.Difference:
                    codec.ApplyDifference(ref restoreState, ref reader, !stepBackward);
                    break;
            }
        }

        restoreCursorFrameId = targetFrameId;
        state = restoreState;
        previousState = restoreState;
        hasPreviousState = true;
        return true;
    }
}
