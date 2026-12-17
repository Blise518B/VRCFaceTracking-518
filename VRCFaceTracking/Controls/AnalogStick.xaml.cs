using Microsoft.UI.Dispatching;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using VirtualKey = Windows.System.VirtualKey;

namespace VRCFaceTracking.Controls;

/// <summary>
/// An on-screen analog stick: <see cref="X"/> and <see cref="Y"/> in -1..1 inside the unit
/// circle, + = right / up. Drag anywhere on it; let go and it springs back to the centre,
/// unless <see cref="Hold"/> is on. Arrow keys nudge it, Esc (or a double click) centres it.
/// </summary>
public sealed partial class AnalogStick : UserControl
{
    private const double KnobSize = 66;
    private const double SpringSeconds = 0.14;

    public static readonly DependencyProperty HueProperty = DependencyProperty.Register(
        nameof(Hue), typeof(Brush), typeof(AnalogStick), new PropertyMetadata(null, OnLookChanged));

    public static readonly DependencyProperty TintProperty = DependencyProperty.Register(
        nameof(Tint), typeof(Brush), typeof(AnalogStick), new PropertyMetadata(null, OnLookChanged));

    public static readonly DependencyProperty EdgeProperty = DependencyProperty.Register(
        nameof(Edge), typeof(Brush), typeof(AnalogStick), new PropertyMetadata(null, OnLookChanged));

    public static readonly DependencyProperty TopLabelProperty = DependencyProperty.Register(
        nameof(TopLabel), typeof(string), typeof(AnalogStick), new PropertyMetadata("", OnLookChanged));

    public static readonly DependencyProperty BottomLabelProperty = DependencyProperty.Register(
        nameof(BottomLabel), typeof(string), typeof(AnalogStick), new PropertyMetadata("", OnLookChanged));

    public static readonly DependencyProperty LeftLabelProperty = DependencyProperty.Register(
        nameof(LeftLabel), typeof(string), typeof(AnalogStick), new PropertyMetadata("", OnLookChanged));

    public static readonly DependencyProperty RightLabelProperty = DependencyProperty.Register(
        nameof(RightLabel), typeof(string), typeof(AnalogStick), new PropertyMetadata("", OnLookChanged));

    public static readonly DependencyProperty HoldProperty = DependencyProperty.Register(
        nameof(Hold), typeof(bool), typeof(AnalogStick), new PropertyMetadata(false, OnHoldChanged));

    /// <summary>The knob and frame colour: the identity hue of what the stick drives.</summary>
    public Brush? Hue
    {
        get => (Brush?)GetValue(HueProperty);
        set => SetValue(HueProperty, value);
    }

    /// <summary>The knob's fill: the same hue's tint.</summary>
    public Brush? Tint
    {
        get => (Brush?)GetValue(TintProperty);
        set => SetValue(TintProperty, value);
    }

    /// <summary>The base's frame: the same hue's mid tone.</summary>
    public Brush? Edge
    {
        get => (Brush?)GetValue(EdgeProperty);
        set => SetValue(EdgeProperty, value);
    }

    public string TopLabel
    {
        get => (string)GetValue(TopLabelProperty);
        set => SetValue(TopLabelProperty, value);
    }

    public string BottomLabel
    {
        get => (string)GetValue(BottomLabelProperty);
        set => SetValue(BottomLabelProperty, value);
    }

    public string LeftLabel
    {
        get => (string)GetValue(LeftLabelProperty);
        set => SetValue(LeftLabelProperty, value);
    }

    public string RightLabel
    {
        get => (string)GetValue(RightLabelProperty);
        set => SetValue(RightLabelProperty, value);
    }

    /// <summary>Stays where it is let go instead of springing back.</summary>
    public bool Hold
    {
        get => (bool)GetValue(HoldProperty);
        set => SetValue(HoldProperty, value);
    }

    public double X { get; private set; }
    public double Y { get; private set; }

    /// <summary>X or Y changed.</summary>
    public event EventHandler? ValueChanged;

    private bool _dragging;
    private DispatcherQueueTimer? _spring;
    private double _springFromX, _springFromY;
    private DateTime _springStart;

    public AnalogStick()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            ApplyLook();
            // The knob's travel is only known once laid out
            KnobShift.X = X * Travel;
            KnobShift.Y = -Y * Travel;
        };
        Unloaded += (_, _) => StopSpring();
        IsEnabledChanged += (_, _) => Opacity = IsEnabled ? 1 : 0.35;
    }

    /// <summary>Centre the stick now.</summary>
    public void Center()
    {
        StopSpring();
        SetPosition(0, 0);
    }

    /// <summary>Put the knob at <paramref name="x"/>, <paramref name="y"/> (a page coming back to a held stick).</summary>
    public void MoveKnob(double x, double y)
    {
        StopSpring();
        SetClamped(x, y);
    }

    private double Travel => Math.Max(1, (Math.Min(Root.ActualWidth, Root.ActualHeight) - KnobSize) / 2);

    private static void OnLookChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((AnalogStick)d).ApplyLook();

    private static void OnHoldChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var stick = (AnalogStick)d;
        if (e.NewValue is false && !stick._dragging)
        {
            stick.SpringBack();
        }
    }

    private void ApplyLook()
    {
        if (Base is null)
        {
            return;
        }

        Base.Stroke = Edge ?? Hue;
        HalfRing.Stroke = Edge;
        Knob.Fill = Tint;
        Knob.Stroke = Hue;
        foreach (var (text, label) in new[] { (TopText, TopLabel), (BottomText, BottomLabel), (LeftText, LeftLabel), (RightText, RightLabel) })
        {
            text.Text = label ?? "";
            text.Foreground = Hue;
        }
    }

    private void Root_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        var point = e.GetCurrentPoint(Root);
        if (e.Pointer.PointerDeviceType == PointerDeviceType.Mouse && !point.Properties.IsLeftButtonPressed)
        {
            return;
        }

        Focus(FocusState.Pointer);
        StopSpring();
        Root.CapturePointer(e.Pointer);
        _dragging = true;
        MoveTo(point.Position);
        e.Handled = true;
    }

    private void Root_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!_dragging)
        {
            return;
        }

        MoveTo(e.GetCurrentPoint(Root).Position);
        e.Handled = true;
    }

    private void Root_PointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (!_dragging)
        {
            return;
        }

        _dragging = false;
        Root.ReleasePointerCaptures();
        if (!Hold)
        {
            SpringBack();
        }
    }

    private void Root_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        Center();
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyRoutedEventArgs e)
    {
        const double step = 0.2;
        switch (e.Key)
        {
            case VirtualKey.Left:
                Nudge(-step, 0);
                break;
            case VirtualKey.Right:
                Nudge(step, 0);
                break;
            case VirtualKey.Up:
                Nudge(0, step);
                break;
            case VirtualKey.Down:
                Nudge(0, -step);
                break;
            case VirtualKey.Escape:
            case VirtualKey.Space:
            case VirtualKey.Enter:
                Center();
                break;
            default:
                base.OnKeyDown(e);
                return;
        }
        e.Handled = true;
    }

    private void Nudge(double dx, double dy)
    {
        StopSpring();
        SetClamped(X + dx, Y + dy);
    }

    private void MoveTo(Point p)
    {
        var travel = Travel;
        var dx = (p.X - Root.ActualWidth / 2) / travel;
        var dy = -(p.Y - Root.ActualHeight / 2) / travel;
        SetClamped(dx, dy);
    }

    private void SetClamped(double x, double y)
    {
        var length = Math.Sqrt(x * x + y * y);
        if (length > 1)
        {
            x /= length;
            y /= length;
        }

        // A hair off centre is centre: a knob let go a pixel off shouldn't leave a 0.01 smile
        if (Math.Abs(x) < 0.02)
        {
            x = 0;
        }
        if (Math.Abs(y) < 0.02)
        {
            y = 0;
        }
        SetPosition(x, y);
    }

    private void SetPosition(double x, double y)
    {
        if (x == X && y == Y)
        {
            return;
        }

        X = x;
        Y = y;
        var travel = Travel;
        KnobShift.X = x * travel;
        KnobShift.Y = -y * travel;
        ValueChanged?.Invoke(this, EventArgs.Empty);
    }

    private void SpringBack()
    {
        if (X == 0 && Y == 0)
        {
            return;
        }

        _springFromX = X;
        _springFromY = Y;
        _springStart = DateTime.UtcNow;
        if (_spring is null)
        {
            _spring = DispatcherQueue.CreateTimer();
            _spring.Interval = TimeSpan.FromMilliseconds(15);
            _spring.Tick += (_, _) => SpringStep();
        }
        _spring.Start();
    }

    private void SpringStep()
    {
        var t = (DateTime.UtcNow - _springStart).TotalSeconds / SpringSeconds;
        if (t >= 1)
        {
            StopSpring();
            SetPosition(0, 0);
            return;
        }

        // Ease out: quick at first, settling into the centre
        var remaining = Math.Pow(1 - t, 3);
        SetPosition(_springFromX * remaining, _springFromY * remaining);
    }

    private void StopSpring() => _spring?.Stop();
}
