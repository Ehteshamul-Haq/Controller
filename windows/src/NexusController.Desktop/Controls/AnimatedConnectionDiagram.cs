using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace NexusController.Desktop.Controls;

public sealed class AnimatedConnectionDiagram : Canvas
{
    private readonly DispatcherTimer _timer;
    private double _progress;
    private double _pulse;

    public AnimatedConnectionDiagram()
    {
        Height = 128;
        _timer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(33)
        };
        _timer.Tick += (_, _) =>
        {
            _progress = (_progress + 0.015) % 1.0;
            _pulse = (_pulse + 0.03) % 1.0;
            InvalidateVisual();
        };
        Loaded += (_, _) => _timer.Start();
        Unloaded += (_, _) => _timer.Stop();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double w = ActualWidth;
        double h = ActualHeight;
        if (w < 120 || h < 60) return;

        var cardBg = new SolidColorBrush(Color.FromRgb(12, 16, 22));
        var trackPen = new Pen(new SolidColorBrush(Color.FromRgb(38, 49, 66)), 3.0) { DashStyle = DashStyles.Dash };
        var nodeBg = new SolidColorBrush(Color.FromRgb(22, 29, 39));
        var nodeStroke = new Pen(new SolidColorBrush(Color.FromRgb(74, 222, 128)), 2.2);
        var accentBrush = new SolidColorBrush(Color.FromRgb(74, 222, 128));
        var glowBrush = new SolidColorBrush(Color.FromArgb(75, 74, 222, 128));
        var textBrush = new SolidColorBrush(Color.FromRgb(209, 213, 219));

        dc.DrawRoundedRectangle(cardBg, new Pen(new SolidColorBrush(Color.FromRgb(31, 40, 54)), 1.0), new Rect(0, 0, w, h), 10, 10);

        double cy = h * 0.44;
        double[] xs = [w * 0.14, w * 0.38, w * 0.62, w * 0.86];
        string[] labels = ["1. Android App", "2. Same Wi-Fi", "3. PC Host (42812)", "4. Xbox 360 Pad"];

        dc.DrawLine(trackPen, new Point(xs[0], cy), new Point(xs[3], cy));

        // Animated pulse ring around Wi-Fi router node
        double ringRadius = 24 + Math.Sin(_pulse * Math.PI) * 10;
        dc.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb(110, 16, 185, 129)), 2.0), new Point(xs[1], cy), ringRadius, ringRadius);

        // Two traveling UDP packet dots
        foreach (double offset in new[] { 0.0, 0.5 })
        {
            double t = (_progress + offset) % 1.0;
            double px = xs[0] + (xs[3] - xs[0]) * t;
            dc.DrawEllipse(glowBrush, null, new Point(px, cy), 11, 11);
            dc.DrawEllipse(accentBrush, null, new Point(px, cy), 5, 5);
        }

        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var typeface = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

        for (int i = 0; i < 4; i++)
        {
            dc.DrawEllipse(nodeBg, nodeStroke, new Point(xs[i], cy), 20, 20);
            var numText = new FormattedText((i + 1).ToString(), System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, 13, accentBrush, dpi);
            dc.DrawText(numText, new Point(xs[i] - numText.Width / 2, cy - numText.Height / 2));

            var lbl = new FormattedText(labels[i], System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, 11.5, textBrush, dpi);
            dc.DrawText(lbl, new Point(xs[i] - lbl.Width / 2, cy + 28));
        }
    }
}
