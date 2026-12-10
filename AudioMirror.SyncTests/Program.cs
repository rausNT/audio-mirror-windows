using System.Buffers.Binary;
using System.Runtime.InteropServices;
using AudioMirrorApp;

if (args.Contains("--hardware"))
{
    var devices = CoreAudio.GetRenderDevices();
    var source = devices.Single(device => device.Name.Contains("Realtek Digital Output", StringComparison.Ordinal));
    var left = devices.Single(device => device.Name.StartsWith("PL2492H Left (", StringComparison.Ordinal));
    var right = devices.Single(device => device.Name.StartsWith("PL2492H (", StringComparison.Ordinal));
    using var engine = new WasapiMirrorEngine(source, left, right, null, 1, 1, 1, 0, 0, 0, true);
    Console.WriteLine(engine.Format.DisplayName);
    Console.WriteLine($"HDMI/DP raw: {engine.FirstJackLatency?.ToString() ?? "unavailable"} / {engine.SecondJackLatency?.ToString() ?? "unavailable"}");

    // Feed digital silence through the source stream without changing the system's routing or volume.
    var client = CoreAudio.ActivateAudioClient(source.Device);
    CoreAudio.IAudioRenderClient? render = null;
    client.GetMixFormat(out var format);
    try
    {
        var session = Guid.Empty;
        client.Initialize(CoreAudio.ShareMode.Shared, CoreAudio.StreamFlags.None,
            CoreAudio.RefTimesPerSecond / 10, 0, format, ref session);
        var iid = CoreAudio.IAudioRenderClientId;
        client.GetService(ref iid, out var service);
        render = (CoreAudio.IAudioRenderClient)service;
        client.GetBufferSize(out var size);
        render.GetBuffer(size, out _);
        render.ReleaseBuffer(size, CoreAudio.BufferFlags.Silent);
        client.Start();
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        var nextReport = 1;
        while (stopwatch.Elapsed.TotalSeconds < 8)
        {
            client.GetCurrentPadding(out var padding);
            if (size > padding)
            {
                render.GetBuffer(size - padding, out _);
                render.ReleaseBuffer(size - padding, CoreAudio.BufferFlags.Silent);
            }
            if (stopwatch.Elapsed.TotalSeconds >= nextReport)
            {
                Console.WriteLine(engine.Sync);
                if (nextReport == 4)
                {
                    engine.UpdateSettings(1, 1, 1, 0, 65, 0, true);
                }
                nextReport++;
            }
            Thread.Sleep(5);
        }
        client.Stop();
    }
    finally
    {
        CoreAudio.CoTaskMemFree(format);
        CoreAudio.ReleaseComObject(render);
        CoreAudio.ReleaseComObject(client);
    }

    Console.WriteLine($"Capture {engine.CapturedFrames}, T1 {engine.FirstWrittenFrames} / missing {engine.FirstDroppedFrames}, T2 {engine.SecondWrittenFrames} / missing {engine.SecondDroppedFrames}");
    Check(engine.LastError is null, engine.LastError?.ToString() ?? "Engine running");
    Check(engine.CapturedFrames > 0 && engine.FirstWrittenFrames > 0 && engine.SecondWrittenFrames > 0,
        "Expected loopback packets and submissions on both targets");
    Check(engine.Sync is { SourceClockReliable: true, OutputClocksReliable: true, PairOffsetMs: double offset } &&
        Math.Abs(offset) < 3, "Expected WASAPI clocks and convergence after changing the manual offset");
    return;
}

var tests = new (string Name, Action Run)[]
{
    ("Independent readers preserve packet tails, silent packets and wraparound", SharedHistory),
    ("PCM and float conversion preserve silence, sign and headroom before gain", SampleFormats),
    ("WASAPI positions and QPC normalize onto one timeline", ClockUnits),
    ("Capture recovers after bad timestamps, discontinuity and packetless idle", CaptureGaps),
    ("Repeated driver discontinuity flags preserve a continuous source clock", RepeatedDriverFlags),
    ("Playback mapping relates submitted frames to the same content", Map),
    ("Tenths of a millisecond survive settings and playback calculations", FractionalDelay),
    ("Three independent clocks converge and maintain distinct manual offsets", SimulatedDrift),
    ("Live timing history keeps signed values and breaks on unreliable clocks and restarts", TimingHistory),
    ("Listening test pans left to right and ends with four equal-channel pulses", ListeningTest),
    ("SDK HDMI/DP sink info layout", JackLayout)
};

foreach (var (name, run) in tests)
{
    run();
    Console.WriteLine($"PASS {name}");
}

static void SharedHistory()
{
    var history = new AudioFrameHistory(6, 2);
    history.Append([128, 128, 192, 64, 224, 32, 255, 0], 4, 2, 8, false, 1);
    var result = new float[2];
    Check(history.Read(0, result), "T1 reads its first frame");
    Check(history.Read(2, result), "T2 can read ahead");
    Near(result[0], 0.75, 0);
    history.AppendSilence(2);
    Check(history.Read(1, result), "T1 can still read the remainder after a silent packet");
    Near(result[0], 0.5, 0);
    Near(result[1], -0.5, 0);
    Check(history.Read(1.5, result), "Fractional read between queued frames");
    Near(result[0], 0.625, 0);
    Check(history.Read(4, result), "Silent packets occupy positions normally");
    Near(result[0], 0, 0);
    history.Append([160, 96, 176, 80], 2, 2, 8, false, 1);
    Check(!history.Read(1, result), "Overrun is reported for the slow reader");
    Check(history.Read(3, result), "Unexpired portion survives wrap");
    Near(result[1], -1, 0);
    Check(history.Read(7.5, result), "Final frame remains available without lookahead");
    Near(result[0], 0.375, 0);
    Check(!history.Read(8, result), "Underrun is reported and returns silence");
    Near(result[0], 0, 0);
    history.AppendSilence(100);
    Check(history.End == 108 && history.Read(107, result) && result.All(x => x == 0),
        "An idle gap longer than the ring advances frame indices without retaining stale samples");
}

static void SampleFormats()
{
    foreach (var (bits, valid, ieeeFloat) in new[] { (8, 8, false), (16, 16, false),
        (24, 24, false), (32, 24, false), (32, 32, false), (32, 32, true) })
    {
        var bytes = new byte[bits / 8];
        var history = new AudioFrameHistory(2, 1);
        var sample = new float[1];
        AudioFrameHistory.WriteSample(bytes, bits, valid, ieeeFloat, -0.75);
        history.Append(bytes, 1, bytes.Length, bits, ieeeFloat, 0.5);
        Check(history.Read(0, sample), "Encoded frame is readable");
        Near(sample[0], -0.375, 0);
        AudioFrameHistory.WriteSample(bytes, bits, valid, ieeeFloat, 0);
        history.Append(bytes, 1, bytes.Length, bits, ieeeFloat, 1);
        Check(history.Read(1, sample), "Encoded silence is readable");
        Near(sample[0], 0, 0);
    }

    var buffer = new byte[4];
    BinaryPrimitives.WriteSingleLittleEndian(buffer, float.NaN);
    var floatHistory = new AudioFrameHistory(2, 1);
    Near(floatHistory.Append(buffer, 1, 4, 32, true, 1), 0, 0);
}

static void ClockUnits()
{
    Near(AudioClockModel.QpcSeconds(913_456_789_000), 91_345.6789, 1e-8);
    Near(AudioClockModel.StreamFrames(192_000, 384_000, 48_000), 24_000, 0);
    Near(AudioClockModel.StreamFrames(22_050, 44_100, 48_000), 24_000, 0);

    var clock = new AudioClockModel(48_000);
    Check(clock.Observe(24_000, 1000), "First valid sample anchors the model");
    Check(!clock.Observe(24_000, 1000.010), "Repeated position is ignored");
    Check(!clock.Observe(30_000, 1000.010), "Timestamp outlier is ignored");
    Near(clock.FrameAt(1000.020), 24_960, 1e-6);
    Near(clock.TimeAt(24_960), 1000.020, 1e-9);
    clock.Reset();
    Check(!clock.HasSample && !clock.HasRate, "Reset invalidates the old stream epoch");
}

static void CaptureGaps()
{
    var timeline = new CaptureTimeline(48_000);
    static ulong Qpc(double seconds) => (ulong)Math.Round(seconds * 10_000_000);
    Check(timeline.Observe(0, 480, 10_000, Qpc(100), 100.010, true, false) == 0,
        "Device frame zero is independent of capture history zero");
    Check(timeline.Observe(480, 480, 999, 0, 100.020, false, false) == 0,
        "Invalid packet keeps frame progression");
    Check(timeline.Observe(960, 480, 10_960, Qpc(100.020), 100.030, true, false) == 0,
        "Good timestamp after bad one rejoins timeline");
    Check(timeline.Observe(1440, 480, 11_920, Qpc(100.040), 100.050, true, true) == 480,
        "Known gap inserts exactly the missing frames");
    var idle = timeline.Observe(2400, 480, 0, Qpc(100.500), 100.510, true, true);
    Check(idle == 21_600 && timeline.Gaps == 2 && timeline.BadTimestamps == 1,
        "Idle return with a reset device counter uses QPC");
    Near(timeline.Clock.FrameAt(100.500), 24_000, 1e-6);

    var earlyDelivery = new CaptureTimeline(48_000);
    for (var i = 0; i <= 120; i++)
    {
        var time = 200 + i * 0.010;
        earlyDelivery.Observe(i * 480, 480, (ulong)(i * 480), Qpc(time), time - 0.065, true, false);
    }
    Check(earlyDelivery.IsReliable(201.2) && earlyDelivery.BadTimestamps == 0,
        "Loopback timestamps can legitimately precede source presentation by a buffer lead");
}

static void RepeatedDriverFlags()
{
    var timeline = new CaptureTimeline(48_000);
    const ulong deviceStart = 90_278_880;
    const ulong qpcStart = 56_098_746_538;
    for (var n = 0; n < 180; n++)
    {
        var index = n * 480;
        var qpc = qpcStart + (ulong)n * 100_000;
        var now = AudioClockModel.QpcSeconds(qpc) - 0.065;
        Check(timeline.Observe(index, 480, deviceStart + (ulong)index, qpc, now,
            timestampValid: true, discontinuity: true) == 0, "Contiguous data requires no inserted silence");
    }

    var time = AudioClockModel.QpcSeconds(qpcStart) + 1.79;
    Check(timeline.IsReliable(time) && timeline.Gaps == 0 && timeline.DiscontinuityFlags == 180,
        "Flags remain visible without resetting a consistent source timeline");
    var nextQpc = qpcStart + 180 * 100_000 + 400_000;
    var nowWithGap = AudioClockModel.QpcSeconds(nextQpc) - 0.065;
    Check(timeline.Observe(86_400, 480, deviceStart + 86_400, nextQpc, nowWithGap,
        timestampValid: true, discontinuity: true) == 1920, "A genuine timestamp jump still inserts missing frames");
    Check(timeline.Gaps == 1, "The confirmed gap is counted separately");
}

static void Map()
{
    var first = new PlaybackMap();
    var second = new PlaybackMap();
    first.Add(240, 40, 100, 1.01, 0);
    second.Add(900, 45, 98, 1.002, 25);
    Check(first.TryGet(250, out var a, out var firstDelay), "First mapping available");
    Check(second.TryGet(900 + (a - 98) / 1.002, out var b, out var secondDelay), "Second mapping available");
    Near(a, b, 1e-9);
    Check(firstDelay == 0 && secondDelay == 25, "Manual delay stays attached to submitted content");
    Check(!first.TryGet(280, out _, out _), "No estimate for unmapped silence");
    first.Clear();
    Check(!first.TryGet(250, out _, out _), "New epoch cannot read old mappings");
}

static void FractionalDelay()
{
    var old = System.Text.Json.JsonSerializer.Deserialize<AppSettings>("{\"FirstDelayMs\":65}")!;
    Check(old.FirstDelayMs == 65m, "Settings with integer offsets still load");
    old.FirstDelayMs = 0.8m;
    var restored = System.Text.Json.JsonSerializer.Deserialize<AppSettings>(
        System.Text.Json.JsonSerializer.Serialize(old))!;
    Check(restored.FirstDelayMs == 0.8m, "Fractional offset survives saving and loading");

    var clock = new AudioClockModel(48_000);
    clock.Observe(0, 1000);
    var baseline = PlaybackSync.SourcePosition(clock, 1001, 0);
    var shifted = PlaybackSync.SourcePosition(clock, 1001, (double)restored.FirstDelayMs);
    Near(baseline - shifted, 38.4, 1e-8);
    var map = new PlaybackMap();
    map.Add(100, 50, shifted, 1, (double)restored.FirstDelayMs);
    Check(map.TryGet(110, out var actual, out var delay), "Mapped position exists");
    Near(actual, shifted + 10, 1e-8);
    Near(delay, 0.8, 1e-8);
}

static void SimulatedDrift()
{
    const int nominalRate = 48_000;
    const double interval = 0.010;
    const double sourceRate = nominalRate * 1.00013;
    var source = new AudioClockModel(nominalRate);
    var outputRates = new[] { nominalRate * 1.0004, nominalRate * 0.99966, nominalRate * 1.00002 };
    var epochs = new[] { 0.001, 0.017, 0.008 };
    var outputs = outputRates.Select(_ => new AudioClockModel(nominalRate)).ToArray();
    var cursors = new[] { -480.0, 480.0, -72.0 };
    var delays = new[] { 0, 65, 110 };
    var phase = new double[outputs.Length];
    var worstPairMs = 0.0;

    for (var tick = 2; tick < 60_002; tick++)
    {
        var time = tick * interval;
        var jitter = 0.00015 * Math.Sin(tick * 0.91);
        source.Observe(Math.Round(time * sourceRate), time + jitter);
        if (tick == 30_000)
        {
            delays[1] += 90;
        }

        for (var i = 0; i < outputs.Length; i++)
        {
            var clock = outputs[i];
            var rate = outputRates[i];
            var rendered = (time - epochs[i]) * rate;
            clock.Observe(Math.Round(rendered), time + jitter * (i - 1));
            const double queued = 1440;
            var tail = clock.TimeAt(rendered + queued);
            var expected = PlaybackSync.SourcePosition(source, tail, delays[i]);
            var step = PlaybackSync.ReadStep(expected - cursors[i], source.Rate, clock.Rate);
            Check(step is > 0.89 and < 1.11, "Correction must be bounded");
            var trueTail = time + queued / rate;
            var ideal = (trueTail - PlaybackSync.BufferSeconds - delays[i] / 1000.0) * sourceRate;
            phase[i] = (ideal - cursors[i]) / sourceRate * 1000;
            cursors[i] += step * rate * interval;
        }

        if (tick is > 1000 and < 30_000 || tick > 31_000)
        {
            worstPairMs = Math.Max(worstPairMs, Math.Abs(phase[0] - phase[1]));
            Check(phase.All(value => Math.Abs(value) < 0.5), "Each output should track the source");
        }
    }

    Near(source.Rate, sourceRate, 1);
    Check(worstPairMs < 0.5, "T1 and T2 converge after start and after live manual change");
    Console.WriteLine($"  Maximum simulated T1/T2 residual after settling: {worstPairMs:F3} ms");
}

static void TimingHistory()
{
    Check(SyncHistory.ClassifyResidual(-1) == SyncHistory.ResidualBand.Good &&
        SyncHistory.ClassifyResidual(1.001) == SyncHistory.ResidualBand.Fair &&
        SyncHistory.ClassifyResidual(-3) == SyncHistory.ResidualBand.Fair &&
        SyncHistory.ClassifyResidual(3.001) == SyncHistory.ResidualBand.Poor &&
        SyncHistory.ClassifyResidual(-10) == SyncHistory.ResidualBand.Poor &&
        SyncHistory.ClassifyResidual(10.001) == SyncHistory.ResidualBand.Severe,
        "Quality bands must use absolute error and the configured boundaries");
    var history = new SyncHistory();
    static WasapiMirrorEngine.SyncSnapshot Snapshot(double time, double raw, double residual) =>
        new(time, true, false, true, true, residual, raw, 0, residual, 0, 0, 0, 0, 0, 0);

    history.Observe(100.1, Snapshot(100, 4, -0.2), newStream: true);
    history.Observe(100.2, Snapshot(100, 4, -0.2), newStream: false);
    Check(history.Points.Count() == 1 && history.Current is { StartsSegment: true },
        "A repeated UI refresh must not duplicate a measurement");
    history.Observe(100.6, Snapshot(100.5, 3, 0.4), newStream: false);
    Check(history.Current is { StartsSegment: false, OffsetMs: 3, ResidualMs: 0.4 }, "Points keep their sign");
    Near(history.AxisLimit(), 5, 0);

    history.Observe(100.8, Snapshot(100.8, 0.3, 0.1) with { SourceClockReliable = false }, newStream: false);
    Check(history.Current is { Provisional: false, LatencyProvisional: true, OffsetMs: 0.3 },
        "The relative timing of mapped outputs is available even while the source clock settles");
    history.Observe(101, Snapshot(101, 0, 0) with { RawPairOffsetMs = null, PairOffsetMs = null }, newStream: false);
    Check(history.Current is null && history.Points.Count() == 3, "Missing timing must leave a gap, never a zero");
    history.Observe(101.6, Snapshot(101.5, 0, 0), newStream: false);
    Check(history.Current is { StartsSegment: true, ResidualMs: 0 }, "A measured zero after the gap is valid");
    history.Observe(102.1, Snapshot(102, 0, 0), newStream: true);
    Check(history.Current is { StartsSegment: true }, "A new stream starts a separate line");
    history.Observe(104, Snapshot(102, 0, 0), newStream: false);
    Check(history.Current is null, "A stale snapshot cannot be shown as live");
    history.Observe(163, null, newStream: false);
    Check(!history.Points.Any() && history.AxisLimit() == 1, "Points expire outside the 60-second window");

    history.Observe(164, Snapshot(164, 0, 0) with { RawPairOffsetMs = null, PairOffsetMs = null,
        FirstLatencyMs = 105, SecondLatencyMs = null, SourceActive = false }, newStream: true);
    Check(history.Current is { FirstLatencyMs: 105, SecondLatencyMs: null, OffsetMs: null },
        "One mapped output must remain visible while draining its queued tail");
    var zoomed = history.LatencyAxis();
    Check(zoomed.Min < 105 && zoomed.Max > 105 && zoomed.Max - zoomed.Min < 0.1,
        "Latency zoom must surround the actual value at a useful scale");
    Near(history.AxisLimit(), 0.02, 1e-12);
    Check(history.VisibleSeconds(166) == 15 && history.VisibleSeconds(181) == 30 &&
        history.VisibleSeconds(199) == 60, "A new trace should use the available width");
    history.Observe(164.5, Snapshot(164.5, 0, 0) with { FirstLatencyMs = 100, SecondLatencyMs = 165 }, false);
    zoomed = history.LatencyAxis();
    Check(zoomed.Min < 100 && zoomed.Max > 165, "Zoom must retain visible latency excursions");

    var clock = new AudioClockModel(48_000);
    clock.Observe(4800, 1000);
    Near(clock.ElapsedMs(2400, 1000.050), 100, 1e-8);

    var receipts = new CaptureTimeline(48_000);
    receipts.Observe(0, 480, 0, 3_019_000_000, 300, true, false);
    Check(!receipts.HasRecentTimestamp(300.10) && receipts.BadTimestamps == 1,
        "A capture timestamp 1.9 seconds in the future must be rejected");
    Near(receipts.ReceiptLatencyMs(479.5, 300.10)!.Value, 100, 1e-8);
    Check(receipts.ReceiptLatencyMs(480, 300.10) is null,
        "The fallback must not attribute an unreceived frame to the previous packet");
    var gap = receipts.Observe(480, 480, 9600, 0, 300.20, false, true);
    Check(gap > 0 && receipts.ReceiptLatencyMs(480, 300.21) is null,
        "Inserted silence must not look like a delivered packet");
    Near(receipts.ReceiptLatencyMs(480 + gap, 300.21)!.Value, 10, 1e-8);
}

static void ListeningTest()
{
    var left = SyncTestSignal.SampleAt(0.201);
    var right = SyncTestSignal.SampleAt(3.301);
    Check(Math.Abs(left.Left) > 0.01 && Math.Abs(left.Right) < 1e-8, "The signal starts on the left");
    Check(Math.Abs(right.Right) > 0.01 && Math.Abs(right.Left) < 1e-8, "The sweep ends on the right");
    for (var start = 4; start < 8; start++)
    {
        var pulse = SyncTestSignal.SampleAt(start + 0.113);
        Check(Math.Abs(pulse.Left) > 0.01 && pulse.Left == pulse.Right, "Pulses must be identical across channels");
        Check(SyncTestSignal.SampleAt(start + 0.5) == (0, 0), "Pulses must stay separate");
    }

    Check(SyncTestSignal.SampleAt(8) == (0, 0), "Playback ends in silence");
}

static void JackLayout()
{
    Check(Marshal.SizeOf<AudioJackInfo.SinkInfo>() == 96, "KSJACK_SINK_INFORMATION size");
    Check(Marshal.OffsetOf<AudioJackInfo.SinkInfo>("AudioLatency").ToInt32() == 8, "AudioLatency offset");
    Check(Marshal.OffsetOf<AudioJackInfo.SinkInfo>("PortLow").ToInt32() == 88, "LUID offset");
}

static void Check(bool condition, string message)
{
    if (!condition)
    {
        throw new InvalidOperationException(message);
    }
}

static void Near(double actual, double expected, double tolerance) =>
    Check(Math.Abs(actual - expected) <= tolerance, $"Expected {expected} ± {tolerance}, got {actual}");
