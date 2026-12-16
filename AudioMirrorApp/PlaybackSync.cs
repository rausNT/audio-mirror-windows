using System.Buffers.Binary;

namespace AudioMirrorApp;

// Positions are in stream frames and timestamps are QPC seconds.
internal sealed class AudioClockModel
{
    private readonly double nominalRate;
    private double anchorFrame;
    private double anchorTime;
    private double windowFrame;
    private double windowTime;
    private double lastFrame;

    public AudioClockModel(double nominalRate)
    {
        this.nominalRate = nominalRate;
        Rate = nominalRate;
    }

    public bool HasSample { get; private set; }
    public bool HasRate { get; private set; }
    public double Rate { get; private set; }
    public double LastTime { get; private set; }

    public static double QpcSeconds(ulong ticks100ns) => ticks100ns / 10_000_000.0;
    public static double StreamFrames(ulong position, ulong frequency, int sampleRate) =>
        (double)position / frequency * sampleRate;

    public double FrameAt(double time) => anchorFrame + (time - anchorTime) * Rate;
    public double TimeAt(double frame) => anchorTime + (frame - anchorFrame) / Rate;
    public double ElapsedMs(double frame, double time) => (FrameAt(time) - frame) * 1000 / Rate;

    public void Reset()
    {
        HasSample = HasRate = false;
        Rate = nominalRate;
    }

    public bool Observe(double frame, double time)
    {
        if (!HasSample)
        {
            anchorFrame = windowFrame = lastFrame = frame;
            anchorTime = windowTime = LastTime = time;
            HasSample = true;
            return true;
        }

        if (time <= LastTime || frame <= lastFrame)
        {
            return false;
        }

        var predicted = FrameAt(time);
        // Reject observations that would move the playback schedule by a device period or more.
        if (Math.Abs(frame - predicted) > nominalRate * 0.020)
        {
            return false;
        }

        var elapsed = time - windowTime;
        if (elapsed >= 1)
        {
            var measured = (frame - windowFrame) / elapsed;
            if (Math.Abs(measured / nominalRate - 1) <= 0.005)
            {
                Rate += (measured - Rate) * 0.25;
                HasRate = true;
            }

            windowFrame = frame;
            windowTime = time;
        }

        anchorFrame = predicted + (frame - predicted) * 0.05;
        anchorTime = LastTime = time;
        lastFrame = frame;
        return true;
    }
}

internal static class PlaybackSync
{
    public const double BufferSeconds = 0.140;

    public static double SourcePosition(AudioClockModel source, double playbackTime, double manualDelayMs) =>
        source.FrameAt(playbackTime - BufferSeconds - manualDelayMs / 1000.0);

    public static double ReadStep(double errorFrames, double sourceRate, double outputRate)
    {
        var phaseSeconds = errorFrames / sourceRate;
        // Correct small errors gradually. Larger manual edits converge faster without a seek.
        var correction = Math.Clamp(phaseSeconds / 0.75, -0.10, 0.10);
        return (sourceRate / outputRate) * (1 + correction);
    }
}

// One bounded capture history, with independent fractional read positions for each output.
internal sealed class AudioFrameHistory(int capacityFrames, int channels)
{
    private readonly float[] samples = new float[checked(capacityFrames * channels)];

    public long End { get; private set; }
    public long Start => Math.Max(0, End - capacityFrames);

    public void AppendSilence(long frames)
    {
        if (frames >= capacityFrames)
        {
            Array.Clear(samples);
            End += frames;
            return;
        }

        for (var i = 0L; i < frames; i++, End++)
        {
            Frame(End).Clear();
        }
    }

    public float Append(ReadOnlySpan<byte> data, int frames, int blockAlign, int bits, bool ieeeFloat, double volume)
    {
        var bytes = bits / 8;
        var peak = 0f;
        for (var frame = 0; frame < frames; frame++, End++)
        {
            var output = Frame(End);
            for (var channel = 0; channel < channels; channel++)
            {
                var value = data.Slice(frame * blockAlign + channel * bytes, bytes);
                output[channel] = (float)(volume * ReadSample(value, bits, ieeeFloat));
                peak = Math.Max(peak, Math.Abs(output[channel]));
            }
        }

        return Math.Min(peak, 1);
    }

    public bool Read(double position, Span<float> output)
    {
        var first = (long)Math.Floor(position);
        if (first < Start || first >= End)
        {
            output.Clear();
            return false;
        }

        var fraction = (float)(position - first);
        var a = Frame(first);
        var b = Frame(Math.Min(first + 1, End - 1));
        for (var channel = 0; channel < channels; channel++)
        {
            output[channel] = a[channel] + (b[channel] - a[channel]) * fraction;
        }

        return true;
    }

    private Span<float> Frame(long frame) =>
        samples.AsSpan((int)(frame % capacityFrames) * channels, channels);

    private static double ReadSample(ReadOnlySpan<byte> data, int bits, bool ieeeFloat)
    {
        if (ieeeFloat)
        {
            var value = BinaryPrimitives.ReadSingleLittleEndian(data);
            return float.IsFinite(value) ? value : 0;
        }

        return bits switch
        {
            8 => (data[0] - 128) / 128.0,
            16 => BinaryPrimitives.ReadInt16LittleEndian(data) / 32768.0,
            24 => (data[0] << 8 | data[1] << 16 | data[2] << 24) / 2147483648.0,
            32 => BinaryPrimitives.ReadInt32LittleEndian(data) / 2147483648.0,
            _ => throw new ArgumentOutOfRangeException(nameof(bits))
        };
    }

    public static void WriteSample(Span<byte> data, int bits, int validBits, bool ieeeFloat, double value)
    {
        value = Math.Clamp(value, -1, 1);
        if (ieeeFloat)
        {
            BinaryPrimitives.WriteSingleLittleEndian(data, (float)value);
            return;
        }

        var scale = 1L << (validBits - 1);
        var sample = Math.Clamp((long)Math.Round(value * scale), -scale, scale - 1) << (bits - validBits);
        switch (bits)
        {
            case 8:
                data[0] = (byte)(sample + 128);
                break;
            case 16:
                BinaryPrimitives.WriteInt16LittleEndian(data, (short)sample);
                break;
            case 24:
                data[0] = (byte)sample;
                data[1] = (byte)(sample >> 8);
                data[2] = (byte)(sample >> 16);
                break;
            case 32:
                BinaryPrimitives.WriteInt32LittleEndian(data, (int)sample);
                break;
        }
    }
}

internal sealed class PlaybackMap
{
    private readonly Segment[] segments = new Segment[512];
    private int next;
    private int count;

    private readonly record struct Segment(long Start, long End, double Source, double Step, double DelayMs);

    public void Clear() => count = next = 0;

    public void Add(long start, int frames, double source, double step, double delayMs)
    {
        segments[next] = new Segment(start, start + frames, source, step, delayMs);
        next = (next + 1) % segments.Length;
        count = Math.Min(count + 1, segments.Length);
    }

    public bool TryGet(double outputFrame, out double sourceFrame, out double delayMs)
    {
        for (var i = 1; i <= count; i++)
        {
            var segment = segments[(next - i + segments.Length) % segments.Length];
            if (outputFrame >= segment.End)
            {
                break;
            }

            if (outputFrame >= segment.Start)
            {
                sourceFrame = segment.Source + (outputFrame - segment.Start) * segment.Step;
                delayMs = segment.DelayMs;
                return true;
            }
        }

        sourceFrame = 0;
        delayMs = 0;
        return false;
    }
}

internal sealed class CaptureTimeline(int sampleRate)
{
    private readonly record struct Receipt(long First, long End, double Time);
    // At 1 ms packets this covers the maximum 2 s manual delay and the sync reserve.
    private readonly Receipt[] receipts = new Receipt[4096];
    private int nextReceipt;
    private int receiptCount;
    private ulong? expectedDeviceFrame;
    private double lastPacketTime = double.NegativeInfinity;
    private double lastTrustedTime = double.NegativeInfinity;

    public AudioClockModel Clock { get; } = new(sampleRate);
    public long Gaps { get; private set; }
    public long DiscontinuityFlags { get; private set; }
    public long BadTimestamps { get; private set; }

    public bool HasRecentTimestamp(double now) => now - lastTrustedTime < 0.25;
    public bool IsReliable(double now) => Clock.HasRate && HasRecentTimestamp(now);

    public double? ReceiptLatencyMs(double frame, double now)
    {
        for (var i = 1; i <= receiptCount; i++)
        {
            var receipt = receipts[(nextReceipt - i + receipts.Length) % receipts.Length];
            if (frame >= receipt.First)
            {
                return frame < receipt.End ? (now - receipt.Time) * 1000 : null;
            }
        }

        return null;
    }

    public long Observe(long nextFrame, int frames, ulong deviceFrame, ulong qpc, double now,
        bool timestampValid, bool discontinuity)
    {
        var time = AudioClockModel.QpcSeconds(qpc);
        // Loopback can deliver frames ahead of their scheduled presentation on the source endpoint.
        // Validate packet continuity against the source clock as well as a broad QPC window.
        timestampValid &= qpc != 0 && Math.Abs(time - now) < 0.5;
        var idleGap = Clock.HasSample && now - lastPacketTime > 0.075;
        lastPacketTime = now;
        var deviceGap = timestampValid && expectedDeviceFrame.HasValue && deviceFrame != expectedDeviceFrame;
        if (discontinuity)
        {
            DiscontinuityFlags++;
        }

        // Some loopback drivers repeatedly flag contiguous packets. Keep the clock fit
        // when both the packet's device position and its QPC timestamp remain consistent.
        var missingTime = timestampValid && Clock.HasSample &&
            Math.Abs(Clock.FrameAt(time) - nextFrame) > sampleRate * 0.020;
        var flaggedGap = discontinuity && (!timestampValid || missingTime);
        var newEpoch = !Clock.HasSample || idleGap || flaggedGap || deviceGap ||
            timestampValid && now - lastTrustedTime > 0.25;
        var gap = 0L;

        if (newEpoch)
        {
            if (Clock.HasSample)
            {
                var estimate = timestampValid ? time : now - frames / (double)sampleRate;
                var missing = Clock.FrameAt(estimate) - nextFrame;
                if (deviceGap && deviceFrame > expectedDeviceFrame &&
                    Math.Abs((deviceFrame - expectedDeviceFrame.Value) - missing) <= sampleRate * 0.020)
                {
                    gap = (long)(deviceFrame - expectedDeviceFrame.Value);
                }
                else if (missing > sampleRate * 0.020)
                {
                    gap = (long)Math.Round(missing);
                }

                if (idleGap || flaggedGap || deviceGap || gap != 0)
                {
                    Gaps++;
                }
                time = Math.Max(estimate, Clock.TimeAt(nextFrame + gap));
            }
            else if (!timestampValid)
            {
                time = now - frames / (double)sampleRate;
            }

            Clock.Reset();
            Clock.Observe(nextFrame + gap, time);
            lastTrustedTime = timestampValid ? now : double.NegativeInfinity;
        }
        else if (timestampValid && Clock.Observe(nextFrame, time))
        {
            lastTrustedTime = now;
        }
        else
        {
            timestampValid = false;
        }

        if (!timestampValid)
        {
            BadTimestamps++;
        }
        expectedDeviceFrame = timestampValid ? deviceFrame + (uint)frames
            : expectedDeviceFrame + (uint)frames;
        var firstFrame = nextFrame + gap;
        receipts[nextReceipt] = new Receipt(firstFrame, firstFrame + frames, now);
        nextReceipt = (nextReceipt + 1) % receipts.Length;
        receiptCount = Math.Min(receiptCount + 1, receipts.Length);
        return gap;
    }
}
