namespace AudioMirrorApp;

internal sealed class SyncHistory
{
    public const int WindowSeconds = 60;
    private const double MaxSampleAge = 1.25;
    private readonly Queue<Point> points = new();
    private Point? previous;

    internal readonly record struct Point(double Time, double OffsetMs, double ResidualMs, bool StartsSegment);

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

        if (snapshot is not { SourceActive: true, EstimatedTiming: false, SourceClockReliable: true,
                OutputClocksReliable: true, RawPairOffsetMs: double offset, PairOffsetMs: double residual } ||
            now - snapshot.Time > MaxSampleAge || !double.IsFinite(offset) || !double.IsFinite(residual))
        {
            previous = null;
            return;
        }

        if (previous is { } last && snapshot.Time <= last.Time)
        {
            return;
        }

        var startsSegment = previous is null || snapshot.Time - previous.Value.Time > MaxSampleAge;
        var point = new Point(snapshot.Time, offset, residual, startsSegment);
        points.Enqueue(point);
        previous = point;
    }

    public double AxisLimit()
    {
        var largest = 1.0;
        foreach (var point in points)
        {
            largest = Math.Max(largest, Math.Max(Math.Abs(point.OffsetMs), Math.Abs(point.ResidualMs)));
        }

        var decade = Math.Pow(10, Math.Floor(Math.Log10(largest)));
        var scaled = largest / decade;
        return (scaled <= 1 ? 1 : scaled <= 2 ? 2 : scaled <= 5 ? 5 : 10) * decade;
    }
}
