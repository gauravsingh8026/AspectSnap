using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using AspectSnap.Services;
using Color = System.Windows.Media.Color;

namespace AspectSnap.Windows;

public partial class CaptureFrameWindow : Window
{
    public const double FrameMargin = 10.0;
    private const double MinViewportSize = 120.0;

    private static readonly SolidColorBrush AccentBrush = FreezeBrush(Color.FromRgb(59, 130, 246));
    private static readonly SolidColorBrush LockedBrush = FreezeBrush(Color.FromRgb(245, 158, 11));
    private static readonly SolidColorBrush FlashBrush = FreezeBrush(Color.FromRgb(16, 185, 129));

    private string? _activeDragHandle;
    private bool _isMovingWithBorder;
    private System.Windows.Point _dragStartCursorDip;
    private Rect _dragStartViewportRect;
    private double _aspectRatio = 1.0;
    private bool _isLocked;
    private readonly DispatcherTimer _flashTimer;

    public event Action? GeometryChanged;

    public CaptureFrameWindow()
    {
        InitializeComponent();

        _flashTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(260) };
        _flashTimer.Tick += (_, _) =>
        {
            _flashTimer.Stop();
            UpdateBorderAppearance();
        };

        MouseMove += OnWindowMouseMove;
        MouseLeftButtonUp += OnWindowMouseLeftButtonUp;
        LocationChanged += (_, _) => GeometryChanged?.Invoke();
        SizeChanged += (_, _) => GeometryChanged?.Invoke();
    }

    public double AspectRatio
    {
        get => _aspectRatio;
        set
        {
            if (value <= 0) return;
            _aspectRatio = value;
        }
    }

    public bool IsLocked
    {
        get => _isLocked;
        set
        {
            _isLocked = value;
            var hwnd = new WindowInteropHelper(this).Handle;
            Win32Interop.SetClickThrough(hwnd, value);
            UpdateBorderAppearance();
            SetHandlesVisibility(value ? Visibility.Collapsed : Visibility.Visible);
        }
    }

    public void SetShowRuleOfThirds(bool show)
    {
        RuleOfThirdsGrid.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
    }

    public Rect GetViewportDipRect()
    {
        double vw = Math.Max(0, Width - 2 * FrameMargin);
        double vh = Math.Max(0, Height - 2 * FrameMargin);
        return new Rect(Left + FrameMargin, Top + FrameMargin, vw, vh);
    }

    public Int32Rect GetPhysicalCaptureRect()
    {
        var source = PresentationSource.FromVisual(this);
        if (source?.CompositionTarget is null)
        {
            var rect = GetViewportDipRect();
            return new Int32Rect((int)Math.Round(rect.X), (int)Math.Round(rect.Y),
                (int)Math.Round(rect.Width), (int)Math.Round(rect.Height));
        }

        System.Windows.Point topLeft = CaptureViewport.PointToScreen(new System.Windows.Point(0, 0));
        System.Windows.Point bottomRight = CaptureViewport.PointToScreen(
            new System.Windows.Point(CaptureViewport.ActualWidth, CaptureViewport.ActualHeight));

        int x = (int)Math.Round(topLeft.X);
        int y = (int)Math.Round(topLeft.Y);
        int w = Math.Max(1, (int)Math.Round(bottomRight.X - topLeft.X));
        int h = Math.Max(1, (int)Math.Round(bottomRight.Y - topLeft.Y));
        return new Int32Rect(x, y, w, h);
    }

    public (double ScaleX, double ScaleY) GetMonitorDpiScale()
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        return (dpi.DpiScaleX, dpi.DpiScaleY);
    }

    public void SetViewportBounds(double viewportLeft, double viewportTop, double viewportWidth, double viewportHeight)
    {
        var clamped = ClampViewportToVirtualScreen(viewportLeft, viewportTop, viewportWidth, viewportHeight);
        Left = clamped.Left - FrameMargin;
        Top = clamped.Top - FrameMargin;
        Width = clamped.Width + 2 * FrameMargin;
        Height = clamped.Height + 2 * FrameMargin;
        GeometryChanged?.Invoke();
    }

    public void ApplyAspectRatioPreservingCenter(double newRatio)
    {
        _aspectRatio = newRatio;
        var current = GetViewportDipRect();
        double centerX = current.X + current.Width / 2.0;
        double centerY = current.Y + current.Height / 2.0;

        // Preserve roughly the same visual area while adapting to the new ratio.
        double currentArea = Math.Max(MinViewportSize * MinViewportSize, current.Width * current.Height);
        double newWidth = Math.Sqrt(currentArea * newRatio);
        double newHeight = newWidth / newRatio;

        if (newWidth < MinViewportSize)
        {
            newWidth = MinViewportSize;
            newHeight = newWidth / newRatio;
        }
        if (newHeight < MinViewportSize)
        {
            newHeight = MinViewportSize;
            newWidth = newHeight * newRatio;
        }

        double maxW = SystemParameters.VirtualScreenWidth - 2 * FrameMargin;
        double maxH = SystemParameters.VirtualScreenHeight - 2 * FrameMargin;
        if (newWidth > maxW)
        {
            newWidth = maxW;
            newHeight = newWidth / newRatio;
        }
        if (newHeight > maxH)
        {
            newHeight = maxH;
            newWidth = newHeight * newRatio;
        }

        SetViewportBounds(centerX - newWidth / 2.0, centerY - newHeight / 2.0, newWidth, newHeight);
    }

    public void SetPhysicalPixelSize(int targetPhysicalWidth, int targetPhysicalHeight)
    {
        var (scaleX, scaleY) = GetMonitorDpiScale();
        double dipW = Math.Max(MinViewportSize, targetPhysicalWidth / scaleX);
        double dipH = Math.Max(MinViewportSize, targetPhysicalHeight / scaleY);

        var current = GetViewportDipRect();
        double centerX = current.X + current.Width / 2.0;
        double centerY = current.Y + current.Height / 2.0;

        SetViewportBounds(centerX - dipW / 2.0, centerY - dipH / 2.0, dipW, dipH);
    }

    public void FlashCaptureSuccess()
    {
        _flashTimer.Stop();
        FrameBorder.BorderBrush = FlashBrush;
        _flashTimer.Start();
    }

    private void UpdateBorderAppearance()
    {
        FrameBorder.BorderBrush = _isLocked ? LockedBrush : AccentBrush;
    }

    private void SetHandlesVisibility(Visibility visibility)
    {
        TopLeftHandle.Visibility = visibility;
        TopRightHandle.Visibility = visibility;
        BottomLeftHandle.Visibility = visibility;
        BottomRightHandle.Visibility = visibility;
        TopEdge.Visibility = visibility;
        BottomEdge.Visibility = visibility;
        LeftEdge.Visibility = visibility;
        RightEdge.Visibility = visibility;
    }

    private void Handle_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_isLocked) return;

        if (sender is FrameworkElement fe && fe.Tag is string handle)
        {
            _dragStartCursorDip = Win32Interop.GetCursorPositionInDip(this);
            _dragStartViewportRect = GetViewportDipRect();

            // Hold Shift while dragging any edge/corner to move the frame instead of resizing.
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
            {
                _isMovingWithBorder = true;
                _activeDragHandle = null;
            }
            else
            {
                _isMovingWithBorder = false;
                _activeDragHandle = handle;
            }

            CaptureMouse();
            e.Handled = true;
        }
    }

    private void OnWindowMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!IsMouseCaptured || (_activeDragHandle is null && !_isMovingWithBorder))
            return;

        System.Windows.Point currentCursorDip = Win32Interop.GetCursorPositionInDip(this);
        double dx = currentCursorDip.X - _dragStartCursorDip.X;
        double dy = currentCursorDip.Y - _dragStartCursorDip.Y;

        if (_isMovingWithBorder)
        {
            SetViewportBounds(
                _dragStartViewportRect.Left + dx,
                _dragStartViewportRect.Top + dy,
                _dragStartViewportRect.Width,
                _dragStartViewportRect.Height);
            return;
        }

        ResizeFromHandle(_activeDragHandle!, dx, dy);
    }

    private void OnWindowMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (IsMouseCaptured)
        {
            ReleaseMouseCapture();
        }
        _activeDragHandle = null;
        _isMovingWithBorder = false;
    }

    private void ResizeFromHandle(string handle, double dx, double dy)
    {
        double startL = _dragStartViewportRect.Left;
        double startT = _dragStartViewportRect.Top;
        double startW = _dragStartViewportRect.Width;
        double startH = _dragStartViewportRect.Height;
        double startR = startL + startW;
        double startB = startT + startH;

        double vsLeft = SystemParameters.VirtualScreenLeft + FrameMargin;
        double vsTop = SystemParameters.VirtualScreenTop + FrameMargin;
        double vsRight = SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - FrameMargin;
        double vsBottom = SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - FrameMargin;

        double ratio = _aspectRatio;

        double minW = ratio >= 1 ? MinViewportSize * ratio : MinViewportSize;
        double minH = minW / ratio;
        if (minH < MinViewportSize)
        {
            minH = MinViewportSize;
            minW = minH * ratio;
        }

        // Compute available width & height from the pinned opposite edges so the anchor never drifts.
        bool anchorsLeft = handle is "E" or "S" or "SE" or "NE" or "N";
        bool anchorsTop = handle is "E" or "W" or "S" or "SE" or "SW";

        double availW = anchorsLeft ? (vsRight - startL) : (startR - vsLeft);
        double availH = anchorsTop ? (vsBottom - startT) : (startB - vsTop);

        double maxW = Math.Max(minW, Math.Min(availW, availH * ratio));
        double maxH = maxW / ratio;

        double newW = startW;
        double newH = startH;

        switch (handle)
        {
            case "E":
                newW = Math.Clamp(startW + dx, minW, maxW);
                newH = newW / ratio;
                SetViewportBounds(startL, startT, newW, newH);
                break;

            case "W":
                newW = Math.Clamp(startW - dx, minW, maxW);
                newH = newW / ratio;
                SetViewportBounds(startR - newW, startT, newW, newH);
                break;

            case "S":
                newH = Math.Clamp(startH + dy, minH, maxH);
                newW = newH * ratio;
                SetViewportBounds(startL, startT, newW, newH);
                break;

            case "N":
                newH = Math.Clamp(startH - dy, minH, maxH);
                newW = newH * ratio;
                SetViewportBounds(startL, startB - newH, newW, newH);
                break;

            case "SE":
                (newW, newH) = ComputeCornerSize(startW + dx, startH + dy, dx, dy, ratio, minW, maxW);
                SetViewportBounds(startL, startT, newW, newH);
                break;

            case "SW":
                (newW, newH) = ComputeCornerSize(startW - dx, startH + dy, -dx, dy, ratio, minW, maxW);
                SetViewportBounds(startR - newW, startT, newW, newH);
                break;

            case "NE":
                (newW, newH) = ComputeCornerSize(startW + dx, startH - dy, dx, -dy, ratio, minW, maxW);
                SetViewportBounds(startL, startB - newH, newW, newH);
                break;

            case "NW":
                (newW, newH) = ComputeCornerSize(startW - dx, startH - dy, -dx, -dy, ratio, minW, maxW);
                SetViewportBounds(startR - newW, startB - newH, newW, newH);
                break;
        }
    }

    private static (double Width, double Height) ComputeCornerSize(
        double candW,
        double candH,
        double signedDx,
        double signedDy,
        double ratio,
        double minW,
        double maxW)
    {
        double w = Math.Abs(signedDx) >= Math.Abs(signedDy) * ratio
            ? candW
            : candH * ratio;

        w = Math.Clamp(w, minW, maxW);
        return (w, w / ratio);
    }

    private static Rect ClampViewportToVirtualScreen(double left, double top, double width, double height)
    {
        double vsLeft = SystemParameters.VirtualScreenLeft;
        double vsTop = SystemParameters.VirtualScreenTop;
        double vsRight = vsLeft + SystemParameters.VirtualScreenWidth;
        double vsBottom = vsTop + SystemParameters.VirtualScreenHeight;

        double clampedW = Math.Clamp(width, MinViewportSize, Math.Max(MinViewportSize, SystemParameters.VirtualScreenWidth - 2 * FrameMargin));
        double clampedH = Math.Clamp(height, MinViewportSize, Math.Max(MinViewportSize, SystemParameters.VirtualScreenHeight - 2 * FrameMargin));

        double clampedL = Math.Clamp(left, vsLeft + FrameMargin, Math.Max(vsLeft + FrameMargin, vsRight - FrameMargin - clampedW));
        double clampedT = Math.Clamp(top, vsTop + FrameMargin, Math.Max(vsTop + FrameMargin, vsBottom - FrameMargin - clampedH));

        return new Rect(clampedL, clampedT, clampedW, clampedH);
    }

    private static SolidColorBrush FreezeBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
