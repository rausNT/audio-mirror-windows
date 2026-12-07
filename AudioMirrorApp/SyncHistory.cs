namespace AudioMirrorApp;

internal sealed class SyncHistory
{
    public const int WindowSeconds = 60;
    private const double MaxSampleAge = 1.25;
    private readonly Queue<Point> points = new();
    private Point? previous;

    internal readonly record struct Point(double Time, double? OffsetMs, double? ResidualMs,
        double? FirstLatencyMs, double? SecondLatencyMs, bool Provisional, bool StartsSegment);

    public IEnumerable<Point> Points => points;
    public Point? Current => previous;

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
        var provisional = snapshot.EstimatedTiming || !snapshot.SourceClockReliable || !snapshot.OutputClocksReliable;
        var point = new Point(snapshot.Time, offset, residual, firstLatency, secondLatency, provisional, startsSegment);
        points.Enqueue(point);
        previous = point;
    }

    public double AxisLimit()
    {
        var largest = 1.0;
        foreach (var point in points)
        {
            largest = Math.Max(largest, Math.Max(Math.Abs(point.OffsetMs ?? 0), Math.Abs(point.ResidualMs ?? 0)));
        }

        return RoundLimit(largest);
    }

    public (double Min, double Max) LatencyAxis()
    {
        var min = 0.0;
        var max = 10.0;
        foreach (var point in points)
        {
            min = Math.Min(min, Math.Min(point.FirstLatencyMs ?? 0, point.SecondLatencyMs ?? 0));
            max = Math.Max(max, Math.Max(point.FirstLatencyMs ?? 0, point.SecondLatencyMs ?? 0));
        }

        return (min < 0 ? -RoundLimit(-min) : 0, RoundLimit(max));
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
