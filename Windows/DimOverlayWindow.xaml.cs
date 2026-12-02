using System.Windows;
using System.Windows.Interop;
using AspectSnap.Services;

namespace AspectSnap.Windows;

public partial class DimOverlayWindow : Window
{
    public DimOverlayWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            Win32Interop.SetClickThrough(hwnd, clickThrough: true, noActivate: true);
        };
    }

    public void UpdateHole(Rect viewportDipRect)
    {
        double vsLeft = SystemParameters.VirtualScreenLeft;
        double vsTop = SystemParameters.VirtualScreenTop;
        double vsWidth = SystemParameters.VirtualScreenWidth;
        double vsHeight = SystemParameters.VirtualScreenHeight;

        if (Left != vsLeft) Left = vsLeft;
        if (Top != vsTop) Top = vsTop;
        if (Width != vsWidth) Width = vsWidth;
        if (Height != vsHeight) Height = vsHeight;

        OuterScreenRect.Rect = new Rect(0, 0, vsWidth, vsHeight);
        InnerHoleRect.Rect = new Rect(
            viewportDipRect.X - vsLeft,
            viewportDipRect.Y - vsTop,
            Math.Max(0, viewportDipRect.Width),
            Math.Max(0, viewportDipRect.Height));
    }
}
