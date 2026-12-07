using System.Diagnostics;
using System.Drawing.Drawing2D;

namespace AudioMirrorApp;

internal sealed class SyncChart : Control
{
    private readonly SyncHistory history = new();
    private double now;
    private string status = "";
    private string latencyStatus = "";
    private WasapiMirrorEngine? previousEngine;

    public SyncChart()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.ResizeRedraw, true);
        TabStop = false;
        AccessibleRole = AccessibleRole.Graphic;
    }

    public void Observe(WasapiMirrorEngine? engine, WasapiMirrorEngine.SyncSnapshot? snapshot)
    {
        now = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
        history.Observe(now, engine?.LastError is null ? snapshot : null, !ReferenceEquals(previousEngine, engine));
        previousEngine = engine;
        status = history.Current is { } point
            ? AppText.F("SyncChartCurrent", Signed(point.OffsetMs), Signed(point.ResidualMs)) +
                (point.Provisional ? "  " + AppText.T("SyncChartProvisional") : "")
            : AppText.T(engine is null ? "SyncChartStopped" :
                engine.LastError is not null ? "SyncChartUnavailable" :
                snapshot is { SourceActive: false } ? "SyncChartIdle" : "SyncChartWaiting");
        latencyStatus = AppText.F("SyncChartLatency",
            Milliseconds(history.Current?.FirstLatencyMs), Milliseconds(history.Current?.SecondLatencyMs));
        AccessibleName = AppText.T("SyncChartTitle");
        AccessibleDescription = status + " " + latencyStatus + " " + AppText.T("SyncChartDirection");
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var colors = FluentTheme.Current;
        var g = e.Graphics;
        g.Clear(colors.Surface);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var height = Font.Height;
        var dpi = DeviceDpi / 96f;
        var gap = (int)Math.Ceiling(5 * dpi);
        var rawColor = colors.SecondaryText;
        var residualColor = colors.Info;
        var limit = history.AxisLimit();
        var (latencyMin, latencyMax) = history.LatencyAxis();
        var maxLabel = AppText.F("SyncChartAxisMs", Signed(limit, "0.##"));
        var latencyLabel = AppText.F("SyncChartAxisMs", latencyMax.ToString("0"));
        var axisWidth = Math.Max(TextRenderer.MeasureText(maxLabel, Font).Width,
            TextRenderer.MeasureText(latencyLabel, Font).Width);
        var left = axisWidth + gap;
        var right = Width - TextRenderer.MeasureText(AppText.T("SyncChartNow"), Font).Width / 2 - gap;
        var top = height + 2 * gap;
        var bottom = Height - 3 * height - 3 * gap;
        var plotHeight = (bottom - top - height - 3 * gap) / 2;
        if (right <= left || plotHeight <= 0)
        {
            return;
        }

        using var fieldBrush = new SolidBrush(colors.SurfaceAlt);
        using var gridPen = new Pen(colors.Border);
        using var zeroPen = new Pen(colors.SecondaryText);
        using var rawPen = new Pen(rawColor, 1.5f * dpi) { DashStyle = DashStyle.Dash };
        using var residualPen = new Pen(residualColor, 2f * dpi);
        using var firstPen = new Pen(colors.Success, 2f * dpi);
        using var secondPen = new Pen(colors.Warning, 2f * dpi) { DashStyle = DashStyle.Dash };
        var offsetPlot = Rectangle.FromLTRB(left, top, right, top + plotHeight);
        var latencyPlot = Rectangle.FromLTRB(left, bottom - plotHeight, right, bottom);
        DrawPlot(offsetPlot, -limit, limit, maxLabel, Signed(-limit, "0.##"));
        DrawPlot(latencyPlot, latencyMin, latencyMax, latencyLabel, latencyMin.ToString("0"));
        DrawCaption(status, 0);
        var latencyKeyY = offsetPlot.Bottom + gap + height / 2;
        var latencyTitle = AppText.T("SyncChartLatencyTitle");
        DrawCaption(latencyTitle, latencyKeyY);
        var firstKey = TextRenderer.MeasureText(latencyTitle, Font).Width + 3 * gap;
        var secondLatencyKey = DrawKey(firstPen,
            AppText.F("SyncChartLatencyFirst", Milliseconds(history.Current?.FirstLatencyMs)), firstKey, latencyKeyY) + 2 * gap;
        DrawKey(secondPen, AppText.F("SyncChartLatencySecond", Milliseconds(history.Current?.SecondLatencyMs)),
            secondLatencyKey, latencyKeyY);
        TimeText(AppText.F("SyncChartSeconds", -SyncHistory.WindowSeconds), left);
        TimeText(AppText.F("SyncChartSeconds", -SyncHistory.WindowSeconds / 2), (left + right) / 2);
        TimeText(AppText.T("SyncChartNow"), right);

        DrawSeries(offsetPlot, rawPen, p => p.OffsetMs, -limit, limit);
        DrawSeries(offsetPlot, residualPen, p => p.ResidualMs, -limit, limit);
        DrawSeries(latencyPlot, firstPen, p => p.FirstLatencyMs, latencyMin, latencyMax);
        DrawSeries(latencyPlot, secondPen, p => p.SecondLatencyMs, latencyMin, latencyMax);

        var keyY = bottom + height + 2 * gap;
        var secondKey = DrawKey(rawPen, AppText.T("SyncChartRaw"), left, keyY) + 2 * gap;
        DrawKey(residualPen, AppText.T("SyncChartResidual"), secondKey, keyY);
        TextRenderer.DrawText(g, AppText.T("SyncChartDirection"), Font,
            new Rectangle(left, keyY + height + gap, Width - left, height), colors.SecondaryText,
            TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);

        void DrawPlot(Rectangle plot, double min, double max, string maxText, string minText)
        {
            g.FillRectangle(fieldBrush, plot);
            for (var tick = 0; tick <= 4; tick++)
            {
                var x = plot.Left + plot.Width * tick / 4;
                g.DrawLine(gridPen, x, plot.Top, x, plot.Bottom);
            }
            g.DrawLine(gridPen, plot.Left, plot.Top, plot.Right, plot.Top);
            g.DrawLine(gridPen, plot.Left, plot.Bottom, plot.Right, plot.Bottom);
            if (min < 0)
            {
                var zero = (int)Math.Round(plot.Bottom + min / (max - min) * plot.Height);
                g.DrawLine(zeroPen, plot.Left, zero, plot.Right, zero);
                if (zero - plot.Top >= height && plot.Bottom - zero >= height)
                {
                    AxisText("0", zero);
                }
            }
            AxisText(maxText, plot.Top);
            AxisText(minText, plot.Bottom);
        }

        void DrawCaption(string text, int y) => TextRenderer.DrawText(g, text, Font,
            new Rectangle(0, y, Width, height), colors.Text,
            TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);

        void AxisText(string label, int y) => TextRenderer.DrawText(g, label, Font,
            new Rectangle(0, y - height / 2, left - gap, height), colors.SecondaryText,
            TextFormatFlags.Right | TextFormatFlags.NoPadding);

        void TimeText(string label, int x)
        {
            var width = TextRenderer.MeasureText(label, Font).Width;
            TextRenderer.DrawText(g, label, Font, new Point(x - width / 2, bottom + gap), colors.SecondaryText);
        }

        int DrawKey(Pen pen, string label, int x, int y)
        {
            var lineWidth = 4 * gap;
            g.DrawLine(pen, x, y + height / 2, x + lineWidth, y + height / 2);
            x += lineWidth + gap;
            TextRenderer.DrawText(g, label, Font, new Point(x, y), colors.Text, TextFormatFlags.NoPadding);
            return x + TextRenderer.MeasureText(label, Font).Width;
        }

        void DrawSeries(Rectangle plot, Pen pen, Func<SyncHistory.Point, double?> select, double min, double max)
        {
            var clip = g.Save();
            g.SetClip(Rectangle.FromLTRB(plot.Left, plot.Top, plot.Right + 1, plot.Bottom + 1));
            using var provisionalPen = new Pen(FluentTheme.Blend(pen.Color, colors.SurfaceAlt, 0.55f), pen.Width)
            {
                DashStyle = pen.DashStyle
            };
            PointF? previous = null;
            var previousProvisional = false;
            foreach (var point in history.Points)
            {
                if (select(point) is not { } value)
                {
                    previous = null;
                    continue;
                }

                var x = plot.Right - (float)((now - point.Time) / SyncHistory.WindowSeconds) * plot.Width;
                var y = plot.Bottom - (float)((value - min) / (max - min)) * plot.Height;
                var position = new PointF(x, y);
                if (!point.StartsSegment && previous is { } start)
                {
                    g.DrawLine(point.Provisional || previousProvisional ? provisionalPen : pen, start, position);
                }
                else
                {
                    g.DrawEllipse(point.Provisional ? provisionalPen : pen, x - dpi, y - dpi, 2 * dpi, 2 * dpi);
                }
                previous = position;
                previousProvisional = point.Provisional;
            }
            g.Restore(clip);
        }
    }

    private static string Signed(double value, string precision = "0.00") =>
        (value >= 0.005 ? "+" : value <= -0.005 ? "−" : "") + Math.Abs(value).ToString(precision);

    private static string Signed(double? value) => value is { } number ? Signed(number, "0.00") : "—";
    private static string Milliseconds(double? value) => value?.ToString("0.0") ?? "—";
}
