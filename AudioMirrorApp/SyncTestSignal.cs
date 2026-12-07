namespace AudioMirrorApp;

internal static class SyncTestSignal
{
    public const int DurationSeconds = 8;

    public static (double Left, double Right) SampleAt(double seconds)
    {
        const double amplitude = 0.075;
        if (seconds < 0 || seconds >= DurationSeconds)
        {
            return (0, 0);
        }

        if (seconds < 3.5)
        {
            var pan = Math.Clamp((seconds - 0.25) / 3, 0, 1) * Math.PI / 2;
            var envelope = Math.Clamp(Math.Min(seconds, 3.5 - seconds) / 0.12, 0, 1);
            var note = Math.Sin(2 * Math.PI * 330 * seconds) +
                0.28 * Math.Sin(2 * Math.PI * 660 * seconds);
            var sample = amplitude * 0.65 * envelope * note;
            return (sample * Math.Cos(pan), sample * Math.Sin(pan));
        }

        var pulse = (seconds - 4) % 1;
        if (seconds < 4 || pulse >= 0.22)
        {
            return (0, 0);
        }

        // A short, gently windowed sweep makes a second arrival easier to hear.
        var window = Math.Sin(Math.PI * pulse / 0.22);
        var chirp = Math.Sin(2 * Math.PI * (420 * pulse + 1800 * pulse * pulse));
        var centered = amplitude * window * window * chirp;
        return (centered, centered);
    }
}
