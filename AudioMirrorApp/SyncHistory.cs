namespace AudioMirrorApp;

internal sealed class SyncHistory
{
    internal enum ResidualBand { Good, Fair, Poor, Severe }

    public static ResidualBand ClassifyResidual(double milliseconds) => Math.Abs(milliseconds) switch
    {
        <= 1 => ResidualBand.Good,
        <= 3 => ResidualBand.Fair,
        <= 10 => ResidualBand.Poor,
        _ => ResidualBand.Severe
    };

    public const int WindowSeconds = 60;
    private const double MaxSampleAge = 1.25;
    private readonly Queue<Point> points = new();
    private Point? previous;

    internal readonly record struct Point(double Time, double? OffsetMs, double? ResidualMs,
        double? FirstLatencyMs, double? SecondLatencyMs, bool Provisional, bool LatencyProvisional,
        bool LatencyFromReceipt, bool StartsSegment);

    public IEnumerable<Point> Points => points;
    public Point? Current => previous;

    public int VisibleSeconds(double now)
    {
        var age = points.TryPeek(out var oldest) ? now - oldest.Time : 0;
        return age <= 15 ? 15 : age <= 30 ? 30 : WindowSeconds;
    }

    public void Observe(double now, WasapiMirrorEngine.SyncSnapshot? snapshot, bool newStream)
    {
        while (points.TryPeek(out var oldest) && oldest.Time < now - WindowSeconds)
        {
            points.Dequeue();
        }

        if (newStream)
        {
            previous = null;
        }

        if (snapshot is null || now - snapshot.Time > MaxSampleAge)
        {
            previous = null;
            return;
        }

        if (previous is { } last && snapshot.Time <= last.Time)
        {
            return;
        }

        var offset = Finite(snapshot.RawPairOffsetMs);
        var residual = Finite(snapshot.PairOffsetMs);
        var firstLatency = Finite(snapshot.FirstLatencyMs);
        var secondLatency = Finite(snapshot.SecondLatencyMs);
        if (offset is null && residual is null && firstLatency is null && secondLatency is null)
        {
            previous = null;
            return;
        }

        var startsSegment = previous is null || snapshot.Time - previous.Value.Time > MaxSampleAge;
        var latencyProvisional = snapshot.EstimatedTiming || !snapshot.SourceClockReliable || !snapshot.OutputClocksReliable;
        var point = new Point(snapshot.Time, offset, residual, firstLatency, secondLatency,
            !snapshot.OutputClocksReliable, latencyProvisional, snapshot.LatencyFromReceipt, startsSegment);
        points.Enqueue(point);
        previous = point;
    }

    public double AxisLimit()
    {
        if (points.Count == 0)
        {
            return 1;
        }

        var largest = 0.02;
        foreach (var point in points)
        {
            largest = Math.Max(largest, Math.Max(Math.Abs(point.OffsetMs ?? 0), Math.Abs(point.ResidualMs ?? 0)));
        }

        return RoundLimit(largest);
    }

    public (double Min, double Max) LatencyAxis()
    {
        var min = double.PositiveInfinity;
        var max = double.NegativeInfinity;
        foreach (var point in points)
        {
            if (point.FirstLatencyMs is { } first)
            {
                min = Math.Min(min, first);
                max = Math.Max(max, first);
            }
            if (point.SecondLatencyMs is { } second)
            {
                min = Math.Min(min, second);
                max = Math.Max(max, second);
            }
        }

        if (!double.IsFinite(min))
        {
            return (0, 10);
        }

        var step = RoundLimit(Math.Max(0.02, (max - min) / 4));
        return ((Math.Floor(min / step) - 1) * step, (Math.Ceiling(max / step) + 1) * step);
    }

    private static double? Finite(double? value) =>
        value is { } number && double.IsFinite(number) ? number : null;

    private static double RoundLimit(double largest)
    {
        var decade = Math.Pow(10, Math.Floor(Math.Log10(largest)));
        var scaled = largest / decade;
        return (scaled <= 1 ? 1 : scaled <= 2 ? 2 : scaled <= 5 ? 5 : 10) * decade;
    }
}
