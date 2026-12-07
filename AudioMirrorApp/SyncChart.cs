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
        var visibleSeconds = history.VisibleSeconds(now);
        var maxLabel = AppText.F("SyncChartAxisMs", Signed(limit, "0.##"));
        var latencyLabel = AppText.F("SyncChartAxisMs", latencyMax.ToString("0.##"));
        var axisWidth = Math.Max(TextRenderer.MeasureText(maxLabel, Font).Width,
            Math.Max(TextRenderer.MeasureText(latencyLabel, Font).Width,
                TextRenderer.MeasureText(latencyMin.ToString("0.##"), Font).Width));
        var left = axisWidth + gap;
        var right = Width - TextRenderer.MeasureText(AppText.T("SyncChartNow"), Font).Width / 2 - gap;
        var top = height + 2 * gap;
        var bottom = Height - 3 * height - 3 * gap;
        var plotHeight = (bottom - top - height - 3 * gap) / 2;
        if (right <= left || plotHeight <= 0)
        {
            return;
        }

        using var gridPen = new Pen(colors.Border);
        using var minorGridPen = new Pen(FluentTheme.Blend(colors.Border, colors.Surface, 0.55f));
        using var zeroPen = new Pen(colors.SecondaryText) { DashStyle = DashStyle.Dot };
        using var rawPen = new Pen(rawColor, 1.4f * dpi) { DashStyle = DashStyle.Dash };
        using var residualPen = new Pen(residualColor, 2.4f * dpi);
        using var firstPen = new Pen(colors.Success, 2.6f * dpi);
        using var secondPen = new Pen(colors.Warning, 1.6f * dpi) { DashStyle = DashStyle.Dash };
        var offsetPlot = Rectangle.FromLTRB(left, top, right, top + plotHeight);
        var latencyPlot = Rectangle.FromLTRB(left, bottom - plotHeight, right, bottom);
        DrawPlot(offsetPlot, -limit, limit, maxLabel, Signed(-limit, "0.##"), residualColor);
        DrawPlot(latencyPlot, latencyMin, latencyMax, latencyLabel, latencyMin.ToString("0.##"), colors.Success);
        DrawCaption(status, 0);
        var latencyKeyY = offsetPlot.Bottom + gap + height / 2;
        var latencyTitle = AppText.T("SyncChartLatencyTitle");
        DrawCaption(latencyTitle, latencyKeyY);
        var firstKey = TextRenderer.MeasureText(latencyTitle, Font).Width + 3 * gap;
        var secondLatencyKey = DrawKey(firstPen,
            AppText.F("SyncChartLatencyFirst", Milliseconds(history.Current?.FirstLatencyMs)), firstKey, latencyKeyY) + 2 * gap;
        DrawKey(secondPen, AppText.F("SyncChartLatencySecond", Milliseconds(history.Current?.SecondLatencyMs)),
            secondLatencyKey, latencyKeyY);
        for (var tick = 0; tick < 3; tick++)
        {
            TimeText(AppText.F("SyncChartSeconds", -visibleSeconds + tick * visibleSeconds / 3),
                left + (right - left) * tick / 3);
        }
        TimeText(AppText.T("SyncChartNow"), right);

        DrawSeries(offsetPlot, residualPen, p => p.ResidualMs, -limit, limit, shadeToZero: true);
        DrawSeries(offsetPlot, rawPen, p => p.OffsetMs, -limit, limit);
        DrawSeries(latencyPlot, firstPen, p => p.FirstLatencyMs, latencyMin, latencyMax);
        DrawSeries(latencyPlot, secondPen, p => p.SecondLatencyMs, latencyMin, latencyMax);

        var keyY = bottom + height + 2 * gap;
        var secondKey = DrawKey(rawPen, AppText.T("SyncChartRaw"), left, keyY) + 2 * gap;
        DrawKey(residualPen, AppText.T("SyncChartResidual"), secondKey, keyY);
        TextRenderer.DrawText(g, AppText.T("SyncChartDirection"), Font,
            new Rectangle(left, keyY + height + gap, Width - left, height), colors.SecondaryText,
            TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);

        void DrawPlot(Rectangle plot, double min, double max, string maxText, string minText, Color accent)
        {
            using var fieldBrush = new LinearGradientBrush(plot,
                FluentTheme.Blend(accent, colors.Surface, colors.Dark ? 0.13f : 0.05f),
                colors.Surface, LinearGradientMode.Vertical);
            g.FillRectangle(fieldBrush, plot);
            for (var tick = 0; tick <= 3; tick++)
            {
                var x = plot.Left + plot.Width * tick / 3;
                g.DrawLine(gridPen, x, plot.Top, x, plot.Bottom);
            }
            for (var tick = 1; tick < 4; tick++)
            {
                var y = plot.Top + plot.Height * tick / 4;
                g.DrawLine(minorGridPen, plot.Left, y, plot.Right, y);
                var value = max - (max - min) * tick / 4;
                if (Math.Abs(value) > 1e-8)
                {
                    AxisText(value.ToString("0.##"), y);
                }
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

        void DrawSeries(Rectangle plot, Pen pen, Func<SyncHistory.Point, double?> select,
            double min, double max, bool shadeToZero = false)
        {
            var clip = g.Save();
            g.SetClip(Rectangle.FromLTRB(plot.Left, plot.Top, plot.Right + 1, plot.Bottom + 1));
            using var provisionalPen = new Pen(FluentTheme.Blend(pen.Color, colors.SurfaceAlt, 0.55f), pen.Width)
            {
                DashStyle = pen.DashStyle
            };
            using var shadeBrush = new SolidBrush(Color.FromArgb(21, pen.Color));
            using var markerBrush = new SolidBrush(pen.Color);
            var segment = new List<PointF>();
            var provisional = false;
            foreach (var point in history.Points)
            {
                if (now - point.Time > visibleSeconds)
                {
                    continue;
                }

                var value = select(point);
                if (!value.HasValue || point.StartsSegment)
                {
                    Flush();
                    if (!value.HasValue)
                    {
                        continue;
                    }
                }
                else if (segment.Count > 0 && provisional != point.Provisional)
                {
                    var end = segment[^1];
                    Flush();
                    segment.Add(end);
                }

                var x = plot.Right - (float)((now - point.Time) / visibleSeconds) * plot.Width;
                var y = plot.Bottom - (float)((value.Value - min) / (max - min)) * plot.Height;
                segment.Add(new PointF(x, y));
                provisional = point.Provisional;
            }
            if (segment.Count > 0 && history.Current is not null && !provisional)
            {
                var end = segment[^1];
                var radius = 2.2f * dpi;
                g.FillEllipse(markerBrush, end.X - radius, end.Y - radius, radius * 2, radius * 2);
            }
            Flush();
            g.Restore(clip);

            void Flush()
            {
                var stroke = provisional ? provisionalPen : pen;
                if (segment.Count >= 2)
                {
                    if (shadeToZero && !provisional)
                    {
                        var zero = plot.Bottom + (float)(min / (max - min)) * plot.Height;
                        var area = new List<PointF>(segment) { new(segment[^1].X, zero), new(segment[0].X, zero) };
                        g.FillPolygon(shadeBrush, area.ToArray());
                    }
                    g.DrawLines(stroke, segment.ToArray());
                }
                else if (segment.Count == 1)
                {
                    var sample = segment[0];
                    g.DrawEllipse(stroke, sample.X - dpi, sample.Y - dpi, 2 * dpi, 2 * dpi);
                }
                segment.Clear();
            }
        }
    }

    private static string Signed(double value, string precision = "0.00") =>
        (value >= 0.005 ? "+" : value <= -0.005 ? "−" : "") + Math.Abs(value).ToString(precision);

    private static string Signed(double? value) => value is { } number ? Signed(number, "0.00") : "—";
    private static string Milliseconds(double? value) => value?.ToString("0.00") ?? "—";
}
