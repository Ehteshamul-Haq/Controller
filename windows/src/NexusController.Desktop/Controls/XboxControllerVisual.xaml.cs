using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using NexusController.Core.Protocol;
using NexusController.Core.VirtualGamepad;

namespace NexusController.Desktop.Controls;

public partial class XboxControllerVisual : UserControl
{
    private static readonly Brush IdleButtonBg = new SolidColorBrush(Color.FromRgb(0x1C, 0x24, 0x2E));
    private static readonly Brush ActiveButtonBg = new SolidColorBrush(Color.FromRgb(0x10, 0xB9, 0x81));
    private static readonly Brush ActiveThumbWellStroke = new SolidColorBrush(Color.FromRgb(0x4A, 0xDE, 0x80));
    private static readonly Brush IdleThumbWellStroke = new SolidColorBrush(Color.FromRgb(0x2F, 0x3B, 0x4C));

    public static readonly DependencyProperty StateProperty =
        DependencyProperty.Register(
            nameof(State),
            typeof(Xbox360ReportState),
            typeof(XboxControllerVisual),
            new PropertyMetadata(Xbox360ReportState.Neutral, OnStateChanged));

    public Xbox360ReportState State
    {
        get => (Xbox360ReportState)GetValue(StateProperty);
        set => SetValue(StateProperty, value);
    }

    public XboxControllerVisual()
    {
        InitializeComponent();
        UpdateVisual(Xbox360ReportState.Neutral);
    }

    private static void OnStateChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is XboxControllerVisual control && e.NewValue is Xbox360ReportState report)
        {
            control.UpdateVisual(report);
        }
    }

    private void UpdateVisual(Xbox360ReportState s)
    {
        ControllerButtons b = s.Buttons;

        SetPressed(ButtonA, b.HasFlag(ControllerButtons.A));
        SetPressed(ButtonB, b.HasFlag(ControllerButtons.B));
        SetPressed(ButtonX, b.HasFlag(ControllerButtons.X));
        SetPressed(ButtonY, b.HasFlag(ControllerButtons.Y));
        SetPressed(LbBorder, b.HasFlag(ControllerButtons.LeftShoulder));
        SetPressed(RbBorder, b.HasFlag(ControllerButtons.RightShoulder));
        SetPressed(StartBorder, b.HasFlag(ControllerButtons.Start));
        SetPressed(BackBorder, b.HasFlag(ControllerButtons.Back));
        SetPressed(DPadUp, b.HasFlag(ControllerButtons.DPadUp));
        SetPressed(DPadDown, b.HasFlag(ControllerButtons.DPadDown));
        SetPressed(DPadLeft, b.HasFlag(ControllerButtons.DPadLeft));
        SetPressed(DPadRight, b.HasFlag(ControllerButtons.DPadRight));

        GuideEllipse.Fill = b.HasFlag(ControllerButtons.Guide) ? ActiveButtonBg : IdleButtonBg;

        LeftStickWell.Stroke = b.HasFlag(ControllerButtons.LeftThumb) ? ActiveThumbWellStroke : IdleThumbWellStroke;
        RightStickWell.Stroke = b.HasFlag(ControllerButtons.RightThumb) ? ActiveThumbWellStroke : IdleThumbWellStroke;

        // Trigger widths (0..94px)
        LtFill.Width = Math.Round((s.LeftTrigger / 255.0) * 94.0, 1);
        LtText.Text = $"LT {s.LeftTrigger}";
        RtFill.Width = Math.Round((s.RightTrigger / 255.0) * 94.0, 1);
        RtText.Text = $"RT {s.RightTrigger}";

        // Left Stick center (128, 148), max travel +/- 24px (Y inverted for screen coordinates)
        double lxNorm = s.LeftStickX / 32767.0;
        double lyNorm = s.LeftStickY / 32767.0;
        Canvas.SetLeft(LeftStickKnob, 128.0 + lxNorm * 24.0);
        Canvas.SetTop(LeftStickKnob, 148.0 - lyNorm * 24.0);

        // Right Stick center (397, 237), max travel +/- 22px
        double rxNorm = s.RightStickX / 32767.0;
        double ryNorm = s.RightStickY / 32767.0;
        Canvas.SetLeft(RightStickKnob, 397.0 + rxNorm * 22.0);
        Canvas.SetTop(RightStickKnob, 237.0 - ryNorm * 22.0);
    }

    private static void SetPressed(Border border, bool pressed)
    {
        border.Background = pressed ? ActiveButtonBg : IdleButtonBg;
    }
}
