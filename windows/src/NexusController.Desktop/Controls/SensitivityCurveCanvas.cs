using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using NexusController.Core.Models;

namespace NexusController.Desktop.Controls;

public sealed class SensitivityCurveCanvas : Canvas
{
    public static readonly DependencyProperty ConfigProperty =
        DependencyProperty.Register(
            nameof(Config),
            typeof(StickSensitivityConfig),
            typeof(SensitivityCurveCanvas),
            new FrameworkPropertyMetadata(new StickSensitivityConfig(), FrameworkPropertyMetadataOptions.AffectsRender, OnChanged));

    public static readonly DependencyProperty LiveInputMagnitudeProperty =
        DependencyProperty.Register(
            nameof(LiveInputMagnitude),
            typeof(double),
            typeof(SensitivityCurveCanvas),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender, OnChanged));

    public StickSensitivityConfig Config
    {
        get => (StickSensitivityConfig)GetValue(ConfigProperty);
        set => SetValue(ConfigProperty, value);
    }

    public double LiveInputMagnitude
    {
        get => (double)GetValue(LiveInputMagnitudeProperty);
        set => SetValue(LiveInputMagnitudeProperty, value);
    }

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is SensitivityCurveCanvas c) c.InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double w = ActualWidth;
        double h = ActualHeight;
        if (w <= 20 || h <= 20) return;

        var bgBrush = new SolidColorBrush(Color.FromRgb(12, 16, 22));
        var gridPen = new Pen(new SolidColorBrush(Color.FromRgb(31, 41, 55)), 1.0);
        var refPen = new Pen(new SolidColorBrush(Color.FromRgb(55, 65, 81)), 1.0) { DashStyle = DashStyles.Dash };
        var dzBrush = new SolidColorBrush(Color.FromArgb(35, 245, 158, 11));
        var curvePen = new Pen(new SolidColorBrush(Color.FromRgb(74, 222, 128)), 2.5);

        dc.DrawRoundedRectangle(bgBrush, gridPen, new Rect(0, 0, w, h), 8, 8);

        // Grid lines
        for (int i = 1; i <= 3; i++)
        {
            double x = w * i / 4.0;
            double y = h * i / 4.0;
            dc.DrawLine(gridPen, new Point(x, 0), new Point(x, h));
            dc.DrawLine(gridPen, new Point(0, y), new Point(w, y));
        }

        // Diagonal 1:1 linear reference
        dc.DrawLine(refPen, new Point(0, h), new Point(w, 0));

        // Deadzone band
        var cfg = Config ?? new StickSensitivityConfig();
        double dzWidth = Math.Clamp(cfg.DeadZone, 0f, 0.48f) * w;
        if (dzWidth > 0)
        {
            dc.DrawRectangle(dzBrush, null, new Rect(0, 0, dzWidth, h));
        }

        // Response curve path
        var geom = new StreamGeometry();
        using (var ctx = geom.Open())
        {
            const int steps = 80;
            for (int i = 0; i <= steps; i++)
            {
                float xNorm = i / (float)steps;
                float yMag = SensitivityProcessor.EvaluateMagnitudeCurve(xNorm, cfg);
                float sensAvg = Math.Clamp((cfg.SensitivityX + cfg.SensitivityY) * 0.5f, 0f, 2.0f);
                float yNorm = Math.Clamp(yMag * sensAvg, 0f, 1f);
                var pt = new Point(xNorm * w, h - yNorm * h);
                if (i == 0) ctx.BeginFigure(pt, false, false);
                else ctx.LineTo(pt, true, false);
            }
        }
        geom.Freeze();
        dc.DrawGeometry(null, curvePen, geom);

        // Live stick dot
        double liveX = Math.Clamp(LiveInputMagnitude, 0.0, 1.0);
        float liveY = Math.Clamp(
            SensitivityProcessor.EvaluateMagnitudeCurve((float)liveX, cfg) * Math.Clamp((cfg.SensitivityX + cfg.SensitivityY) * 0.5f, 0f, 2f),
            0f, 1f);
        dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(16, 185, 129)), new Pen(Brushes.White, 1.5), new Point(liveX * w, h - liveY * h), 5.5, 5.5);
    }
}
