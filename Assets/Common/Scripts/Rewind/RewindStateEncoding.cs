using System;

/// <summary>
/// Compact, allocation-free payload writer used by centralized rewind state
/// channels. The global timeline clones the written range into its immutable
/// frame data.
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
    public void WriteVector2(UnityEngine.Vector2 value) { WriteSingle(value.x); WriteSingle(value.y); }
    public void WriteVector3(UnityEngine.Vector3 value) { WriteSingle(value.x); WriteSingle(value.y); WriteSingle(value.z); }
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
