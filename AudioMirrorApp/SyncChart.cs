using System.Diagnostics;
using System.Drawing.Drawing2D;

namespace AudioMirrorApp;

internal sealed class SyncChart : Control
{
    private readonly SyncHistory history = new();
    private double now;
    private string status = "";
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
            ? AppText.F("SyncChartCurrent", Signed(point.OffsetMs), Signed(point.ResidualMs))
            : AppText.T(engine is null ? "SyncChartStopped" : "SyncChartWaiting");
        AccessibleName = AppText.T("SyncChartTitle");
        AccessibleDescription = status + " " + AppText.T("SyncChartDirection");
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
        var maxLabel = AppText.F("SyncChartAxisMs", Signed(limit, "0.##"));
        var axisWidth = TextRenderer.MeasureText(maxLabel, Font).Width;
        var left = axisWidth + gap;
        var right = Width - TextRenderer.MeasureText(AppText.T("SyncChartNow"), Font).Width / 2 - gap;
        var top = height + 2 * gap;
        var bottom = Height - 3 * height - 3 * gap;
        if (right <= left || bottom <= top)
        {
            return;
        }

        using var fieldBrush = new SolidBrush(colors.SurfaceAlt);
        using var gridPen = new Pen(colors.Border);
        using var zeroPen = new Pen(colors.SecondaryText);
        using var rawPen = new Pen(rawColor, 1.5f * dpi) { DashStyle = DashStyle.Dash };
        using var residualPen = new Pen(residualColor, 2f * dpi);
        g.FillRectangle(fieldBrush, left, top, right - left, bottom - top);
        var center = (top + bottom) / 2;
        for (var tick = 0; tick <= 4; tick++)
        {
            var x = left + (right - left) * tick / 4;
            g.DrawLine(gridPen, x, top, x, bottom);
        }
        g.DrawLine(gridPen, left, top, right, top);
        g.DrawLine(zeroPen, left, center, right, center);
        g.DrawLine(gridPen, left, bottom, right, bottom);

        TextRenderer.DrawText(g, status, Font, new Rectangle(0, 0, Width, height + gap), colors.Text,
            TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        AxisText(maxLabel, top);
        AxisText("0", center);
        AxisText(Signed(-limit, "0.##"), bottom);
        TimeText(AppText.F("SyncChartSeconds", -SyncHistory.WindowSeconds), left);
        TimeText(AppText.F("SyncChartSeconds", -SyncHistory.WindowSeconds / 2), (left + right) / 2);
        TimeText(AppText.T("SyncChartNow"), right);

        var clip = g.Save();
        g.SetClip(new Rectangle(left, top, right - left + 1, bottom - top + 1));
        DrawSeries(rawPen, residual: false);
        DrawSeries(residualPen, residual: true);
        g.Restore(clip);

        var keyY = bottom + height + 2 * gap;
        var secondKey = DrawKey(rawPen, AppText.T("SyncChartRaw"), left, keyY) + 2 * gap;
        DrawKey(residualPen, AppText.T("SyncChartResidual"), secondKey, keyY);
        TextRenderer.DrawText(g, AppText.T("SyncChartDirection"), Font,
            new Rectangle(left, keyY + height + gap, Width - left, height), colors.SecondaryText,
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

        void DrawSeries(Pen pen, bool residual)
        {
            PointF? previous = null;
            foreach (var point in history.Points)
            {
                var value = residual ? point.ResidualMs : point.OffsetMs;
                var x = right - (float)((now - point.Time) / SyncHistory.WindowSeconds) * (right - left);
                var y = center - (float)(value / limit) * (bottom - top) / 2;
                var position = new PointF(x, y);
                if (!point.StartsSegment && previous is { } start)
                {
                    g.DrawLine(pen, start, position);
                }
                else
                {
                    g.DrawEllipse(pen, x - dpi, y - dpi, 2 * dpi, 2 * dpi);
                }
                previous = position;
            }
        }
    }

    private static string Signed(double value, string precision = "0.00") =>
        (value >= 0.005 ? "+" : value <= -0.005 ? "−" : "") + Math.Abs(value).ToString(precision);
}
