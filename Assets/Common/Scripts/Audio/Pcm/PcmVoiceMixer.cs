using System;
using System.Threading;

/// <summary>Requests sent from the main thread and applied exactly once by the audio thread.</summary>
public enum PcmVoiceCommandKind
{
    Start,
    Stop,
    Seek,
    /// <summary>Change playback rate without moving the playhead (used for drift chasing).</summary>
    SetRate,
    /// <summary>Retarget a live voice's per-channel gain without restarting it (plan B0/3.8).</summary>
    SetGain,
    StopAll
}

public readonly struct PcmVoiceCommand
{
    public PcmVoiceCommand(
        PcmVoiceCommandKind kind,
        ulong voiceId,
        ulong sourceId = 0UL,
        double playheadFrames = 0d,
        double rate = 1d,
        int channels = 1,
        int frameCount = 0,
        bool loop = false,
        float gain = 1f,
        long startSourceFrame = 0L,
        int priority = 0,
        float gainLeft = -1f,
        float gainRight = -1f)
    {
        Kind = kind;
        VoiceId = voiceId;
        SourceId = sourceId;
        PlayheadFrames = playheadFrames;
        Rate = rate;
        Channels = Math.Max(1, channels);
        FrameCount = Math.Max(0, frameCount);
        Loop = loop;
        Gain = gain;
        StartSourceFrame = startSourceFrame;
        Priority = priority;
        GainLeft = gainLeft;
        GainRight = gainRight;
    }

    public PcmVoiceCommandKind Kind { get; }
    public ulong VoiceId { get; }
    public ulong SourceId { get; }
    public double PlayheadFrames { get; }
    public double Rate { get; }
    public int Channels { get; }
    public int FrameCount { get; }
    public bool Loop { get; }
    public float Gain { get; }
    /// <summary>Source frame the voice was asked to start at, kept for diagnostics.</summary>
    public long StartSourceFrame { get; }

    /// <summary>Preemption weight: a starting voice may steal a lower-priority voice (BGM uses the highest).</summary>
    public int Priority { get; }

    /// <summary>Per-channel gain; negative means "derive from <see cref="Gain"/> (mono)".</summary>
    public float GainLeft { get; }
    public float GainRight { get; }
}

/// <summary>
/// Single-producer / single-consumer command ring. The main thread enqueues, the audio thread
/// drains; neither blocks and the audio thread never allocates.
///
/// A "latest batch wins" channel is not enough here: the main thread publishes every frame while
/// the audio callback runs about 45 times a second, so a Start command would regularly be
/// overwritten before it was ever read and the sound would simply never play. Commands therefore
/// have to be queued, not replaced, and the producer is told when the ring is full so it can
/// retry instead of dropping a Start or a Stop.
/// </summary>
public sealed class PcmVoiceCommandQueue
{
    private readonly PcmVoiceCommand[] entries;
    private readonly int mask;
    private long writeIndex;
    private long readIndex;
    private long droppedCount;

    public PcmVoiceCommandQueue(int capacity = 1024)
    {
        var size = 1;
        while (size < Math.Max(2, capacity))
        {
            size <<= 1;
        }

        entries = new PcmVoiceCommand[size];
        mask = size - 1;
    }

    public int Capacity => entries.Length;
    /// <summary>Commands enqueued so far. Advisory: read by the main thread for diagnostics.</summary>
    public long WrittenCount => Volatile.Read(ref writeIndex);
    /// <summary>Commands drained so far. Advisory: written by the audio thread.</summary>
    public long ReadCount => Volatile.Read(ref readIndex);
    public int PendingCount => (int)(Volatile.Read(ref writeIndex) - Volatile.Read(ref readIndex));
    /// <summary>Enqueue attempts that failed because the consumer had stopped draining.</summary>
    public long DroppedCount => Interlocked.Read(ref droppedCount);

    /// <summary>Main thread only. Returns false when the ring is full and the caller must retry.</summary>
    public bool TryEnqueue(PcmVoiceCommand command)
    {
        var write = writeIndex;
        if (write - Volatile.Read(ref readIndex) >= entries.Length)
        {
            Interlocked.Increment(ref droppedCount);
            return false;
        }

        entries[(int)(write & mask)] = command;
        Volatile.Write(ref writeIndex, write + 1);
        return true;
    }

    /// <summary>Audio thread only. Returns false when there is nothing left to apply.</summary>
    public bool TryDequeue(out PcmVoiceCommand command)
    {
        var read = readIndex;
        if (read >= Volatile.Read(ref writeIndex))
        {
            command = default;
            return false;
        }

        command = entries[(int)(read & mask)];
        Volatile.Write(ref readIndex, read + 1);
        return true;
    }
}

/// <summary>
/// Audio-thread owned playback state for one sound. The playhead advances by exactly
/// <see cref="Rate"/> per output frame, so a continuous stream can never be skipped or repeated.
/// </summary>
public struct PcmVoice
{
    public ulong VoiceId;
    public ulong SourceId;
    public double PlayheadFrames;
    public double Rate;
    public int Channels;
    public int FrameCount;
    public bool Loop;
    public float Gain;
    /// <summary>Preemption weight carried over from the Start command.</summary>
    public int Priority;
    /// <summary>
    /// Per-channel gain. Both default to 0 with <see cref="Gain"/> set, which the mixer reads as
    /// "mono"; use <see cref="SetStereoGain"/> to place the voice in the stereo field.
    /// </summary>
    public float GainLeft;
    public float GainRight;
    public bool Active;
    public long StartSourceFrame;

    /// <summary>Places the voice in the stereo field. Keeps <see cref="Gain"/> as the mono fallback.</summary>
    public void SetStereoGain(float left, float right)
    {
        GainLeft = left;
        GainRight = right;
    }
    /// <summary>Monotonic creation order, used to steal the oldest voice when the pool is full.</summary>
    public long StartOrder;
}

/// <summary>
/// Mixes PCM voices into the destination buffer. Unity-independent so the same code can be
/// covered by Edit-mode tests.
/// </summary>
public static class PcmVoiceMixer
{
    /// <summary>
    /// Slot allocation policy (plan B0). A starting voice takes a free slot; when the table is full
    /// it preempts the <em>lowest priority</em> voice, oldest first, and it may never preempt a voice
    /// of equal or higher priority — that is what keeps BGM alive while 30 sound effects play.
    /// Pure and allocation-free so the policy can be unit-tested without an audio device.
    /// </summary>
    public static bool TrySelectSlot(PcmVoice[] voices, int capacity, int incomingPriority, out int slot, out bool stolen)
    {
        stolen = false;
        slot = -1;
        if (voices == null || voices.Length == 0)
        {
            return false;
        }

        var limit = Math.Min(Math.Max(0, capacity), voices.Length);
        for (var index = 0; index < limit; index++)
        {
            if (!voices[index].Active)
            {
                slot = index;
                return true;
            }
        }

        var victimSlot = -1;
        var victimPriority = int.MaxValue;
        var victimOrder = long.MaxValue;
        for (var index = 0; index < limit; index++)
        {
            var voice = voices[index];
            if (voice.Priority > victimPriority)
            {
                continue;
            }

            if (voice.Priority == victimPriority && voice.StartOrder >= victimOrder)
            {
                continue;
            }

            victimPriority = voice.Priority;
            victimOrder = voice.StartOrder;
            victimSlot = index;
        }

        if (victimSlot < 0 || victimPriority > incomingPriority)
        {
            // Every slot holds something at least as important: drop this Start instead of stealing.
            return false;
        }

        slot = victimSlot;
        stolen = true;
        return true;
    }

    /// <summary>Above this playback rate the mixer averages across the step to limit aliasing.</summary>
    public const double AntiAliasingRateThreshold = 2d;
    private const int MaxAntiAliasingTaps = 4;

    /// <summary>
    /// Mixes every active voice into <paramref name="destination"/>. Returns the number of
    /// voices that produced at least one sample in this buffer, so a one-shot that ends inside
    /// the callback still counts for the callback that played it.
    /// </summary>
    public static int Mix(
        float[] destination,
        int destinationChannels,
        PcmVoice[] voices,
        int voiceCapacity,
        double transportRate,
        PcmCacheSnapshot cache,
        bool useHermite,
        ulong diagnosticSourceId,
        float[] diagnosticScratch,
        out int missingFrameCount,
        out int stoppedVoiceCount)
    {
        if (destination == null)
        {
            throw new ArgumentNullException(nameof(destination));
        }

        if (destinationChannels <= 0 || destination.Length < destinationChannels)
        {
            throw new ArgumentOutOfRangeException(nameof(destinationChannels));
        }

        var frameCount = destination.Length / destinationChannels;
        Array.Clear(destination, 0, destination.Length);
        missingFrameCount = 0;
        stoppedVoiceCount = 0;
        if (voices == null || voiceCapacity <= 0 || frameCount == 0)
        {
            return 0;
        }

        cache ??= PcmCacheSnapshot.Empty;
        var hasDiagnosticScratch = diagnosticSourceId != 0UL &&
                                   diagnosticScratch != null &&
                                   diagnosticScratch.Length >= destination.Length;
        if (hasDiagnosticScratch)
        {
            Array.Clear(diagnosticScratch, 0, destination.Length);
        }

        var activeVoiceCount = 0;
        var limit = Math.Min(voiceCapacity, voices.Length);

        // A zero transport rate means the time axis is frozen: every playhead must hold where it is.
        // Writing the same frame into the whole buffer would be a DC hold (a thump, not silence), so
        // the frozen state emits silence while keeping every voice alive for the resume.
        if (transportRate == 0d)
        {
            for (var index = 0; index < limit; index++)
            {
                var frozenVoice = voices[index];
                if (frozenVoice.Active && frozenVoice.FrameCount > 0 && frozenVoice.Channels > 0)
                {
                    activeVoiceCount++;
                }
            }

            return activeVoiceCount;
        }

        for (var index = 0; index < limit; index++)
        {
            var voice = voices[index];
            if (!voice.Active || voice.FrameCount <= 0 || voice.Channels <= 0)
            {
                continue;
            }

            var advance = voice.Rate * transportRate;
            var playhead = voice.PlayheadFrames;
            var mixedAnyFrame = false;
            var isDiagnosticVoice = voice.SourceId == diagnosticSourceId;
            for (var frame = 0; frame < frameCount; frame++)
            {
                if (!voice.Loop && (playhead < 0d || playhead >= voice.FrameCount))
                {
                    // One-shot finished: stop it and leave the rest of the buffer to other voices.
                    voice.Active = false;
                    stoppedVoiceCount++;
                    break;
                }

                var destinationOffset = frame * destinationChannels;
                var frameMissing = false;
                for (var channel = 0; channel < destinationChannels; channel++)
                {
                    var sourceChannel = voice.Channels == 1 ? 0 : Math.Min(channel, voice.Channels - 1);
                    var sample = SampleSource(
                        cache,
                        voice,
                        sourceChannel,
                        playhead,
                        advance,
                        useHermite,
                        out var missing);
                    if (missing)
                    {
                        frameMissing = true;
                        continue;
                    }

                    // Per-channel gain (plan B0): a voice that never set stereo gains stays mono, so
                    // every existing caller keeps the exact behaviour it had before.
                    var channelGain = ResolveChannelGain(voice, channel, destinationChannels);
                    var value = sample * channelGain;
                    destination[destinationOffset + channel] += value;
                    if (hasDiagnosticScratch && isDiagnosticVoice)
                    {
                        diagnosticScratch[destinationOffset + channel] += value;
                    }
                }

                if (frameMissing)
                {
                    missingFrameCount++;
                }

                mixedAnyFrame = true;
                playhead += advance;
                if (voice.Loop)
                {
                    playhead = PositiveModulo(playhead, voice.FrameCount);
                }
            }

            if (mixedAnyFrame)
            {
                voice.PlayheadFrames = playhead;
                activeVoiceCount++;
            }

            voices[index] = voice;
        }

        ClampDestination(destination);
        if (!hasDiagnosticScratch || diagnosticSourceId == 0UL)
        {
            return activeVoiceCount;
        }

        // The diagnostic pass is clamped separately so the waveform panel shows the
        // un-clamped contribution of the observed source.
        ClampDestination(diagnosticScratch);
        return activeVoiceCount;
    }

    private static float SampleSource(
        PcmCacheSnapshot cache,
        PcmVoice voice,
        int channel,
        double playhead,
        double advance,
        bool useHermite,
        out bool missing)
    {
        var magnitude = Math.Abs(advance);
        if (magnitude > AntiAliasingRateThreshold)
        {
            // Down-sampling: average a few taps spread across the step so frequencies above the
            // new Nyquist limit are attenuated instead of folding back.
            var taps = Math.Min(MaxAntiAliasingTaps, Math.Max(2, (int)Math.Ceiling(magnitude)));
            var sum = 0f;
            var taken = 0;
            for (var tap = 0; tap < taps; tap++)
            {
                var offset = advance * (tap / (double)(taps - 1));
                if (TryReadSample(cache, voice, channel, playhead + offset, out var tapSample))
                {
                    sum += tapSample;
                    taken++;
                }
            }

            if (taken == 0)
            {
                missing = true;
                return 0f;
            }

            missing = false;
            return sum / taken;
        }

        if (!useHermite)
        {
            var value = SampleLinear(cache, voice, channel, playhead, out missing);
            return value;
        }

        var baseFrame = Math.Floor(playhead);
        var t = (float)(playhead - baseFrame);
        if (!TryReadSample(cache, voice, channel, baseFrame - 1d, out var p0) ||
            !TryReadSample(cache, voice, channel, baseFrame, out var p1) ||
            !TryReadSample(cache, voice, channel, baseFrame + 1d, out var p2) ||
            !TryReadSample(cache, voice, channel, baseFrame + 2d, out var p3))
        {
            // Fall back to linear at block edges where a neighbour frame is not resident yet.
            var fallback = SampleLinear(cache, voice, channel, playhead, out var fallbackMissing);
            missing = fallbackMissing;
            return fallback;
        }

        missing = false;
        return CubicHermite(p0, p1, p2, p3, t);
    }

    private static float SampleLinear(
        PcmCacheSnapshot cache,
        PcmVoice voice,
        int channel,
        double playhead,
        out bool missing)
    {
        var baseFrame = Math.Floor(playhead);
        if (!TryReadSample(cache, voice, channel, baseFrame, out var a))
        {
            missing = true;
            return 0f;
        }

        if (!TryReadSample(cache, voice, channel, baseFrame + 1d, out var b))
        {
            missing = false;
            return a;
        }

        missing = false;
        var t = (float)(playhead - baseFrame);
        return a + (b - a) * t;
    }

    private static bool TryReadSample(
        PcmCacheSnapshot cache,
        PcmVoice voice,
        int channel,
        double frame,
        out float value)
    {
        value = 0f;
        var frameIndex = (long)Math.Floor(frame);
        if (voice.Loop)
        {
            frameIndex = PositiveModulo(frameIndex, voice.FrameCount);
        }
        else if (frameIndex < 0L || frameIndex >= voice.FrameCount)
        {
            return false;
        }

        if (!cache.TryGetBlock(voice.SourceId, frameIndex, out var block) || block.Samples == null)
        {
            return false;
        }

        var sourceChannel = block.Channels == 1 ? 0 : Math.Min(channel, block.Channels - 1);
        var offset = (int)(frameIndex - block.StartFrame) * block.Channels + sourceChannel;
        if (offset < 0 || offset >= block.Samples.Length)
        {
            return false;
        }

        value = block.Samples[offset];
        return true;
    }

    private static float CubicHermite(float p0, float p1, float p2, float p3, float t)
    {
        var a = 2f * p1;
        var b = p2 - p0;
        var c = 2f * p0 - 5f * p1 + 4f * p2 - p3;
        var d = -p0 + 3f * p1 - 3f * p2 + p3;
        return 0.5f * (a + t * (b + t * (c + t * d)));
    }

    private static long PositiveModulo(long value, long modulo)
    {
        if (modulo <= 0L)
        {
            return 0L;
        }

        var result = value % modulo;
        return result < 0L ? result + modulo : result;
    }

    private static double PositiveModulo(double value, double modulo)
    {
        if (modulo <= 0d)
        {
            return 0d;
        }

        var result = value % modulo;
        return result < 0d ? result + modulo : result;
    }

    private static void ClampDestination(float[] destination)
    {
        for (var index = 0; index < destination.Length; index++)
        {
            var value = destination[index];
            destination[index] = value > 1f ? 1f : value < -1f ? -1f : value;
        }
    }

    /// <summary>
    /// Resolves the gain for one output channel. Voices that never called
    /// <see cref="PcmVoice.SetStereoGain"/> carry their mono gain in <see cref="PcmVoice.Gain"/>
    /// and keep the old behaviour: the same value on every channel.
    /// </summary>
    private static float ResolveChannelGain(in PcmVoice voice, int channel, int destinationChannels)
    {
        var hasStereo = voice.GainLeft != 0f || voice.GainRight != 0f;
        if (!hasStereo)
        {
            return voice.Gain;
        }

        if (destinationChannels <= 1)
        {
            return (voice.GainLeft + voice.GainRight) * 0.5f;
        }

        return channel == 0 ? voice.GainLeft : voice.GainRight;
    }
}
