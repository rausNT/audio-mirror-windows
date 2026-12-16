using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace AudioMirrorApp;

internal sealed class WasapiMirrorEngine : IDisposable
{
    private const int PumpIntervalMs = 4;
    private const uint HighResolutionTimer = 0x00000002;
    private const uint TimerModifyAndSynchronize = 0x00100002;

    [DllImport("avrt.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr AvSetMmThreadCharacteristics(string taskName, ref uint taskIndex);

    [DllImport("avrt.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AvRevertMmThreadCharacteristics(IntPtr taskHandle);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern SafeWaitHandle CreateWaitableTimerEx(IntPtr attributes, string? name,
        uint flags, uint access);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWaitableTimer(SafeWaitHandle timer, in long dueTime, int period,
        IntPtr completion, IntPtr argument, [MarshalAs(UnmanagedType.Bool)] bool resume);

    [DllImport("kernel32.dll")]
    private static extern uint WaitForSingleObject(SafeWaitHandle handle, uint timeout);

    private enum ChannelMode { Stereo, LeftToMono, RightToMono }

    internal sealed record SyncSnapshot(
        double Time,
        bool SourceActive, bool EstimatedTiming, bool SourceClockReliable, bool OutputClocksReliable,
        double? PairOffsetMs, double? RawPairOffsetMs, double? FirstErrorMs, double? SecondErrorMs,
        double FirstPpm, double SecondPpm, long CaptureGaps, long DiscontinuityFlags, long BadTimestamps, long Underruns,
        double? FirstLatencyMs = null, double? SecondLatencyMs = null, bool LatencyFromReceipt = false);

    private sealed class RenderSink : IDisposable
    {
        private sealed record Settings(double Gain, double DelayMs, ChannelMode Mode);

        private readonly CoreAudio.IAudioClient client;
        private readonly CoreAudio.IAudioRenderClient render;
        private readonly CoreAudio.IAudioClock? clock;
        private readonly ulong clockFrequency;
        private readonly AudioClockModel clockModel;
        private readonly PlaybackMap map = new();
        private readonly uint fillFrames;
        private readonly AudioFormatInfo format;
        private readonly bool ieeeFloat;
        private readonly byte[] transfer;
        private readonly float[] samples;
        private Settings settings;
        private double? cursor;
        private long submitted;
        private double lastWriteTime;
        private double lastClockQuery;
        private int consecutiveUnderruns;
        private float level;

        public RenderSink(CoreAudio.IMMDevice device, IntPtr waveFormat, AudioFormatInfo format,
            double gain, double delayMs, ChannelMode mode)
        {
            this.format = format;
            ieeeFloat = IsFloat(format);
            settings = ValidateSettings(gain, delayMs, mode);
            clockModel = new AudioClockModel(format.SampleRate);
            samples = new float[format.Channels];
            JackLatency = AudioJackInfo.ReadLatency(device);
            client = CoreAudio.ActivateAudioClient(device);
            try
            {
                var session = Guid.Empty;
                client.Initialize(CoreAudio.ShareMode.Shared,
                    CoreAudio.StreamFlags.AutoconvertPcm | CoreAudio.StreamFlags.SrcDefaultQuality,
                    CoreAudio.RefTimesPerSecond / 10, 0, waveFormat, ref session);
                client.GetBufferSize(out var bufferFrames);
                client.GetDevicePeriod(out var period, out _);
                var targetSeconds = Math.Max(0.065, 4 * period / (double)CoreAudio.RefTimesPerSecond);
                fillFrames = Math.Min(bufferFrames, (uint)Math.Ceiling(targetSeconds * format.SampleRate));
                transfer = new byte[checked((int)fillFrames * format.BlockAlign)];

                var iid = CoreAudio.IAudioRenderClientId;
                client.GetService(ref iid, out var service);
                render = (CoreAudio.IAudioRenderClient)service;
                try
                {
                    iid = typeof(CoreAudio.IAudioClock).GUID;
                    client.GetService(ref iid, out service);
                    clock = (CoreAudio.IAudioClock)service;
                    clock.GetFrequency(out clockFrequency);
                }
                catch (Exception ex) when (ex is COMException or UnauthorizedAccessException)
                {
                    // This output can still play using an estimate from padding.
                }
            }
            catch
            {
                CoreAudio.ReleaseComObject(render);
                CoreAudio.ReleaseComObject(client);
                throw;
            }
        }

        public ushort? JackLatency { get; }
        public long WrittenFrames { get; private set; }
        public long DroppedFrames { get; private set; }
        public long Underruns { get; private set; }
        public float Level => Volatile.Read(ref level);
        public double Ppm { get; private set; }

        private static Settings ValidateSettings(double gain, double delayMs, ChannelMode mode)
        {
            if (!double.IsFinite(gain) || gain <= 0 || gain > 8)
            {
                throw new ArgumentOutOfRangeException(nameof(gain), "Gain must be from 0.01 to 8.");
            }

            if (!double.IsFinite(delayMs) || delayMs is < 0 or > 2000)
            {
                throw new ArgumentOutOfRangeException(nameof(delayMs), "Delay must be from 0 to 2000 ms.");
            }

            return new Settings(gain, delayMs, mode);
        }

        public void SetSettings(double gain, double delayMs, ChannelMode mode) =>
            Volatile.Write(ref settings, ValidateSettings(gain, delayMs, mode));

        public void Prefill()
        {
            render.GetBuffer(fillFrames, out _);
            render.ReleaseBuffer(fillFrames, CoreAudio.BufferFlags.Silent);
            submitted = fillFrames;
        }

        public void Start()
        {
            client.Start();
            lastWriteTime = Now();
        }

        public bool HasClock(double now) =>
            clockModel.HasSample && now - clockModel.LastTime < 0.25;

        public bool HasStableClock(double now) => HasClock(now) && clockModel.HasRate;

        public bool TryGetPlayingFrame(double now, out double sourceFrame, out double delayMs)
        {
            sourceFrame = 0;
            delayMs = 0;
            return HasClock(now) && map.TryGet(clockModel.FrameAt(now), out sourceFrame, out delayMs);
        }

        public void Pump(AudioFrameHistory history, AudioClockModel source, bool sourceActive)
        {
            client.GetCurrentPadding(out var padding);
            var now = Now();
            if (padding == 0)
            {
                // A starvation gap breaks the relationship between submitted frames and clock position.
                // Restart the stream epoch, leaving the shared source history intact.
                Underruns++;
                if (++consecutiveUnderruns >= 5)
                {
                    throw new InvalidOperationException("WASAPI output repeatedly exhausted its buffer.");
                }
                client.Stop();
                client.Reset();
                clockModel.Reset();
                lastClockQuery = 0;
                map.Clear();
                cursor = null;
                Prefill();
                Start();
                return;
            }

            ObserveClock(now);
            if (padding >= fillFrames)
            {
                if (now - lastWriteTime > 2)
                {
                    throw new InvalidOperationException("WASAPI output stopped consuming audio.");
                }
                return;
            }

            var frames = (int)(fillFrames - padding);
            var current = Volatile.Read(ref settings);
            var clockAvailable = HasClock(now);
            var outputRate = clockAvailable ? clockModel.Rate : format.SampleRate;
            // Stream frame submitted is the next frame to append. Padding is only a fallback.
            var tailTime = clockAvailable ? clockModel.TimeAt(submitted) : now + padding / outputRate;
            var desired = source.HasSample
                ? PlaybackSync.SourcePosition(source, tailTime, current.DelayMs)
                : 0;
            var position = cursor ?? desired;
            var step = PlaybackSync.ReadStep(desired - position, source.Rate, outputRate);
            Ppm = (step - 1) * 1_000_000;

            var firstContent = -1;
            var contentFrames = 0;
            var bytes = format.Bits / 8;
            var validBits = format.ValidBits is > 0 && format.ValidBits <= format.Bits
                ? format.ValidBits : format.Bits;
            var selectedChannel = current.Mode == ChannelMode.RightToMono ? 1 : 0;
            var split = current.Mode != ChannelMode.Stereo && format.Channels >= 2;
            var peak = 0f;
            for (var i = 0; i < frames; i++)
            {
                var frame = position + i * step;
                if (source.HasSample && history.Read(frame, samples))
                {
                    contentFrames++;
                    if (firstContent < 0)
                    {
                        firstContent = i;
                    }
                }
                else
                {
                    if (source.HasSample && frame >= 0 &&
                        (frame < history.Start || sourceActive && frame >= history.End))
                    {
                        DroppedFrames++;
                    }
                }

                for (var channel = 0; channel < format.Channels; channel++)
                {
                    var value = samples[split ? selectedChannel : channel] * current.Gain;
                    var offset = i * format.BlockAlign + channel * bytes;
                    AudioFrameHistory.WriteSample(transfer.AsSpan(offset, bytes), format.Bits,
                        validBits, ieeeFloat, value);
                    peak = Math.Max(peak, (float)Math.Min(Math.Abs(value), 1));
                }
            }

            var anyContent = firstContent >= 0;
            render.GetBuffer((uint)frames, out var output);
            try
            {
                if (anyContent)
                {
                    Marshal.Copy(transfer, 0, output, frames * format.BlockAlign);
                }
            }
            finally
            {
                render.ReleaseBuffer((uint)frames,
                    anyContent ? CoreAudio.BufferFlags.None : CoreAudio.BufferFlags.Silent);
            }

            if (source.HasSample)
            {
                if (cursor.HasValue || anyContent)
                {
                    cursor = position + frames * step;
                }
                if (anyContent)
                {
                    map.Add(submitted + firstContent, contentFrames, position + firstContent * step, step, current.DelayMs);
                }
            }
            submitted += frames;
            WrittenFrames += contentFrames;
            lastWriteTime = now;
            consecutiveUnderruns = 0;
            Volatile.Write(ref level, Math.Max(peak, level * 0.82f));
        }

        private void ObserveClock(double now)
        {
            if (clock is null || clockFrequency == 0 || now - lastClockQuery < 0.010)
            {
                return;
            }

            lastClockQuery = now;
            var result = clock.GetPosition(out var position, out var qpc);
            if (result < 0)
            {
                Marshal.ThrowExceptionForHR(result);
            }

            var time = AudioClockModel.QpcSeconds(qpc);
            if (result != 0 || position == 0 || time > now + 0.010 || now - time > 0.25)
            {
                return;
            }

            if (!HasClock(now))
            {
                clockModel.Reset();
            }
            clockModel.Observe(AudioClockModel.StreamFrames(position, clockFrequency, format.SampleRate), time);
        }

        public void Dispose()
        {
            StopClient(client);
            CoreAudio.ReleaseComObject(clock);
            CoreAudio.ReleaseComObject(render);
            CoreAudio.ReleaseComObject(client);
        }
    }

    private volatile bool cancellationRequested;
    private readonly Thread worker;
    private CoreAudio.IAudioClient captureAudioClient = null!;
    private CoreAudio.IAudioCaptureClient captureClient = null!;
    private CoreAudio.IAudioEndpointVolume sourceEndpointVolume = null!;
    private RenderSink firstSink = null!;
    private RenderSink secondSink = null!;
    private RenderSink? thirdSink;
    private AudioFrameHistory history = null!;
    private CaptureTimeline timeline = null!;
    private bool ieeeFloat;
    private byte[] captureTransfer = [];
    private AudioEndpointVolumeInfo sourceEndpointVolumeInfo = new(false, 1.0f);
    private double lastSourceVolumeRead;
    private double lastPacketTime = double.NegativeInfinity;
    private double lastDiagnosticTime;
    private SyncSnapshot? sync;
    private Exception? lastError;
    private long lastProgress;

    public WasapiMirrorEngine(AudioDeviceInfo source, AudioDeviceInfo firstTarget, AudioDeviceInfo secondTarget,
        AudioDeviceInfo? thirdTarget, double firstGain, double secondGain, double thirdGain,
        double firstDelayMs, double secondDelayMs, double thirdDelayMs, bool splitLeftRight)
    {
        var ids = new[] { source.Id, firstTarget.Id, secondTarget.Id, thirdTarget?.Id };
        if (ids.Distinct(StringComparer.OrdinalIgnoreCase).Count() != ids.Length)
        {
            throw new InvalidOperationException("Source and targets must be different devices.");
        }

        SourceName = source.Name;
        FirstTargetName = firstTarget.Name;
        SecondTargetName = secondTarget.Name;
        ThirdTargetName = thirdTarget?.Name;

        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        worker = new Thread(() => Run(ids, started, firstGain, secondGain, thirdGain,
            firstDelayMs, secondDelayMs, thirdDelayMs, splitLeftRight))
        {
            IsBackground = true,
            Name = "AudioMirror WASAPI"
        };
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
        started.Task.GetAwaiter().GetResult();
    }

    private void Run(string?[] ids, TaskCompletionSource started, double firstGain, double secondGain,
        double thirdGain, double firstDelayMs, double secondDelayMs, double thirdDelayMs, bool splitLeftRight)
    {
        CoreAudio.IMMDeviceEnumerator? enumerator = null;
        CoreAudio.IMMDevice? source = null;
        CoreAudio.IMMDevice? firstTarget = null;
        CoreAudio.IMMDevice? secondTarget = null;
        CoreAudio.IMMDevice? thirdTarget = null;
        IntPtr waveFormat = IntPtr.Zero;
        IntPtr audioTask = IntPtr.Zero;
        try
        {
            enumerator = CoreAudio.CreateDeviceEnumerator();
            enumerator.GetDevice(ids[0]!, out source);
            enumerator.GetDevice(ids[1]!, out firstTarget);
            enumerator.GetDevice(ids[2]!, out secondTarget);
            if (ids[3] is { } thirdId)
            {
                enumerator.GetDevice(thirdId, out thirdTarget);
            }

            captureAudioClient = CoreAudio.ActivateAudioClient(source);
            sourceEndpointVolume = CoreAudio.ActivateEndpointVolume(source);
            captureAudioClient.GetMixFormat(out waveFormat);
            Format = AudioFormatInfo.FromPointer(waveFormat);
            ieeeFloat = IsFloat(Format);
            var pcm = Format.FormatTag == 1 || Format.SubFormat == CoreAudio.PcmSubFormat;
            if (!(ieeeFloat && Format.Bits == 32 || pcm && Format.Bits is 8 or 16 or 24 or 32) ||
                Format.BlockAlign != Format.Channels * (Format.Bits / 8))
            {
                throw new NotSupportedException($"Unsupported loopback mix format: {Format.DisplayName}");
            }

            history = new AudioFrameHistory(Format.SampleRate * 3, Format.Channels);
            timeline = new CaptureTimeline(Format.SampleRate);
            var session = Guid.Empty;
            captureAudioClient.Initialize(CoreAudio.ShareMode.Shared, CoreAudio.StreamFlags.Loopback,
                CoreAudio.RefTimesPerSecond / 4, 0, waveFormat, ref session);
            firstSink = new RenderSink(firstTarget, waveFormat, Format, firstGain, firstDelayMs,
                splitLeftRight ? ChannelMode.LeftToMono : ChannelMode.Stereo);
            secondSink = new RenderSink(secondTarget, waveFormat, Format, secondGain, secondDelayMs,
                splitLeftRight ? ChannelMode.RightToMono : ChannelMode.Stereo);
            if (thirdTarget is not null)
            {
                thirdSink = new RenderSink(thirdTarget, waveFormat, Format, thirdGain, thirdDelayMs, ChannelMode.Stereo);
            }

            var captureServiceId = CoreAudio.IAudioCaptureClientId;
            captureAudioClient.GetService(ref captureServiceId, out var service);
            captureClient = (CoreAudio.IAudioCaptureClient)service;
            uint taskIndex = 0;
            audioTask = AvSetMmThreadCharacteristics("Pro Audio", ref taskIndex);
            using var pumpTimer = CreateWaitableTimerEx(IntPtr.Zero, null, HighResolutionTimer,
                TimerModifyAndSynchronize);
            long firstTick = -PumpIntervalMs * TimeSpan.TicksPerMillisecond;
            var useTimer = !pumpTimer.IsInvalid && SetWaitableTimer(pumpTimer, in firstTick,
                PumpIntervalMs, IntPtr.Zero, IntPtr.Zero, false);

            firstSink.Prefill();
            secondSink.Prefill();
            thirdSink?.Prefill();
            firstSink.Start();
            secondSink.Start();
            thirdSink?.Start();
            captureAudioClient.Start();
            Volatile.Write(ref lastProgress, Stopwatch.GetTimestamp());
            started.SetResult();
            CaptureLoop(useTimer ? pumpTimer : null);
        }
        catch (Exception ex)
        {
            if (!started.TrySetException(ex))
            {
                Volatile.Write(ref lastError, ex);
            }
        }
        finally
        {
            if (audioTask != IntPtr.Zero)
            {
                AvRevertMmThreadCharacteristics(audioTask);
            }
            ReleaseAudio();
            if (waveFormat != IntPtr.Zero)
            {
                CoreAudio.CoTaskMemFree(waveFormat);
            }
            CoreAudio.ReleaseComObject(thirdTarget);
            CoreAudio.ReleaseComObject(secondTarget);
            CoreAudio.ReleaseComObject(firstTarget);
            CoreAudio.ReleaseComObject(source);
            CoreAudio.ReleaseComObject(enumerator);
        }
    }

    public string SourceName { get; }
    public string FirstTargetName { get; }
    public string SecondTargetName { get; }
    public string? ThirdTargetName { get; }
    public string TargetNames => ThirdTargetName is null
        ? $"{FirstTargetName}, {SecondTargetName}"
        : $"{FirstTargetName}, {SecondTargetName}, {ThirdTargetName}";
    public AudioFormatInfo Format { get; private set; } = null!;
    public long Packets { get; private set; }
    public long CapturedFrames { get; private set; }
    public long FirstWrittenFrames => firstSink.WrittenFrames;
    public long FirstDroppedFrames => firstSink.DroppedFrames;
    public long SecondWrittenFrames => secondSink.WrittenFrames;
    public long SecondDroppedFrames => secondSink.DroppedFrames;
    public long ThirdWrittenFrames => thirdSink?.WrittenFrames ?? 0;
    public long ThirdDroppedFrames => thirdSink?.DroppedFrames ?? 0;
    public float SourceLevel { get; private set; }
    public float FirstLevel => firstSink.Level;
    public float SecondLevel => secondSink.Level;
    public float ThirdLevel => thirdSink?.Level ?? 0;
    public Exception? LastError => Volatile.Read(ref lastError);
    public bool IsStalled => Stopwatch.GetElapsedTime(Volatile.Read(ref lastProgress)).TotalSeconds > 4;
    public SyncSnapshot? Sync => Volatile.Read(ref sync);
    public ushort? FirstJackLatency => firstSink.JackLatency;
    public ushort? SecondJackLatency => secondSink.JackLatency;

    public void UpdateSettings(double firstGain, double secondGain, double thirdGain,
        double firstDelayMs, double secondDelayMs, double thirdDelayMs, bool splitLeftRight)
    {
        firstSink.SetSettings(firstGain, firstDelayMs, splitLeftRight ? ChannelMode.LeftToMono : ChannelMode.Stereo);
        secondSink.SetSettings(secondGain, secondDelayMs, splitLeftRight ? ChannelMode.RightToMono : ChannelMode.Stereo);
        thirdSink?.SetSettings(thirdGain, thirdDelayMs, ChannelMode.Stereo);
    }

    public void Dispose()
    {
        cancellationRequested = true;
        // The worker still owns its COM services if a driver call delays shutdown.
        worker.Join(TimeSpan.FromSeconds(2));
    }

    private void ReleaseAudio()
    {
        if (captureAudioClient is not null)
        {
            StopClient(captureAudioClient);
        }
        firstSink?.Dispose();
        secondSink?.Dispose();
        thirdSink?.Dispose();
        CoreAudio.ReleaseComObject(captureClient);
        CoreAudio.ReleaseComObject(captureAudioClient);
        CoreAudio.ReleaseComObject(sourceEndpointVolume);
    }

    private static void StopClient(CoreAudio.IAudioClient client)
    {
        try
        {
            client.Stop();
        }
        catch (Exception ex) when (ex is COMException or UnauthorizedAccessException)
        {
            // The endpoint may have been unplugged.
        }
    }

    private AudioEndpointVolumeInfo ReadSourceEndpointVolume(double now)
    {
        if (now - lastSourceVolumeRead >= 0.050)
        {
            lastSourceVolumeRead = now;
            try
            {
                sourceEndpointVolume.GetMute(out var muted);
                sourceEndpointVolume.GetMasterVolumeLevelScalar(out var volume);
                sourceEndpointVolumeInfo = new AudioEndpointVolumeInfo(muted, volume);
            }
            catch (Exception ex) when (ex is COMException or UnauthorizedAccessException)
            {
                sourceEndpointVolumeInfo = new AudioEndpointVolumeInfo(false, 1.0f);
            }
        }

        return sourceEndpointVolumeInfo;
    }

    private void CaptureLoop(SafeWaitHandle? pumpTimer)
    {
        while (!cancellationRequested)
        {
            captureClient.GetNextPacketSize(out var packetFrames);
            while (packetFrames != 0 && !cancellationRequested)
            {
                captureClient.GetBuffer(out var buffer, out var frames, out var flags, out var device, out var qpc);
                if (frames == 0)
                {
                    break;
                }

                try
                {
                    var now = Now();
                    var isTrusted = (flags & CoreAudio.BufferFlags.TimestampError) == 0;
                    var discontinuity = (flags & CoreAudio.BufferFlags.DataDiscontinuity) != 0;
                    var gap = timeline.Observe(history.End, (int)frames, device, qpc, now, isTrusted, discontinuity);
                    history.AppendSilence(gap);
                    StorePacket(buffer, (int)frames, flags, now);
                    Packets++;
                    CapturedFrames += frames;
                    lastPacketTime = now;
                }
                finally
                {
                    captureClient.ReleaseBuffer(frames);
                }

                captureClient.GetNextPacketSize(out packetFrames);
            }

            var sourceActive = Now() - lastPacketTime < 0.075;
            if (!sourceActive)
            {
                SourceLevel *= 0.96f;
            }
            firstSink.Pump(history, timeline.Clock, sourceActive);
            secondSink.Pump(history, timeline.Clock, sourceActive);
            thirdSink?.Pump(history, timeline.Clock, sourceActive);
            PublishDiagnostics(Now(), sourceActive);
            Volatile.Write(ref lastProgress, Stopwatch.GetTimestamp());
            if (pumpTimer is null || WaitForSingleObject(pumpTimer, 2 * PumpIntervalMs) == uint.MaxValue)
            {
                Thread.Sleep(PumpIntervalMs);
            }
        }
    }

    private void StorePacket(IntPtr buffer, int frames, CoreAudio.BufferFlags flags, double now)
    {
        var volume = ReadSourceEndpointVolume(now);
        SourceLevel *= 0.82f;
        if ((flags & CoreAudio.BufferFlags.Silent) != 0 || volume.IsSilent)
        {
            history.AppendSilence(frames);
            return;
        }

        var bytes = frames * Format.BlockAlign;
        if (captureTransfer.Length < bytes)
        {
            captureTransfer = new byte[bytes];
        }
        Marshal.Copy(buffer, captureTransfer, 0, bytes);
        SourceLevel = Math.Max(SourceLevel, history.Append(captureTransfer, frames, Format.BlockAlign,
            Format.Bits, ieeeFloat, volume.Volume));
    }

    private void PublishDiagnostics(double now, bool sourceActive)
    {
        if (now - lastDiagnosticTime < 0.25)
        {
            return;
        }

        lastDiagnosticTime = now;
        var clock = timeline.Clock;
        double? firstError = null;
        double? secondError = null;
        double? offset = null;
        double? rawOffset = null;
        double? firstLatency = null;
        double? secondLatency = null;
        var recentSourceTime = timeline.HasRecentTimestamp(now);
        if (clock.HasSample)
        {
            var firstAvailable = firstSink.TryGetPlayingFrame(now, out var first, out var firstDelay);
            var secondAvailable = secondSink.TryGetPlayingFrame(now, out var second, out var secondDelay);
            if (firstAvailable)
            {
                firstError = (PlaybackSync.SourcePosition(clock, now, firstDelay) - first) * 1000 / clock.Rate;
                firstLatency = recentSourceTime ? clock.ElapsedMs(first, now) : timeline.ReceiptLatencyMs(first, now);
            }
            if (secondAvailable)
            {
                secondError = (PlaybackSync.SourcePosition(clock, now, secondDelay) - second) * 1000 / clock.Rate;
                secondLatency = recentSourceTime ? clock.ElapsedMs(second, now) : timeline.ReceiptLatencyMs(second, now);
            }
            if (firstAvailable && secondAvailable)
            {
                rawOffset = (first - second) * 1000 / clock.Rate;
                // The source's absolute QPC anchor cancels when comparing simultaneous outputs.
                offset = rawOffset - (secondDelay - firstDelay);
            }
        }

        var estimatedTiming = !recentSourceTime || !firstSink.HasClock(now) || !secondSink.HasClock(now);
        Volatile.Write(ref sync, new SyncSnapshot(now, sourceActive, estimatedTiming, timeline.IsReliable(now),
            firstSink.HasStableClock(now) && secondSink.HasStableClock(now), offset, rawOffset, firstError, secondError,
            firstSink.Ppm, secondSink.Ppm, timeline.Gaps, timeline.DiscontinuityFlags, timeline.BadTimestamps,
            firstSink.Underruns + secondSink.Underruns + (thirdSink?.Underruns ?? 0),
            firstLatency, secondLatency, !recentSourceTime));
    }

    private static bool IsFloat(AudioFormatInfo format) =>
        format.FormatTag == 3 || format.SubFormat == CoreAudio.IeeeFloatSubFormat;

    private static double Now() => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
}
