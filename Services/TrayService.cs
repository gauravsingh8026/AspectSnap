using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace AspectSnap.Services;

public sealed class TrayService : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly Icon _trayIcon;
    private readonly ToolStripMenuItem _toggleMenuItem;
    private readonly ToolStripMenuItem _captureMenuItem;
    private bool _disposed;

    public event Action? ToggleFrameRequested;
    public event Action? CaptureRequested;
    public event Action? OpenFolderRequested;
    public event Action? ExitRequested;

    public TrayService()
    {
        _trayIcon = CreateFrameIcon();

        var menu = new ContextMenuStrip();
        _toggleMenuItem = new ToolStripMenuItem("Show / Hide Frame (Ctrl+Alt+H)", null, (_, _) => ToggleFrameRequested?.Invoke());
        _captureMenuItem = new ToolStripMenuItem("Capture Now (Ctrl+Alt+A)", null, (_, _) => CaptureRequested?.Invoke());
        menu.Items.Add(_toggleMenuItem);
        menu.Items.Add(_captureMenuItem);
        menu.Items.Add("Open Captures Folder", null, (_, _) => OpenFolderRequested?.Invoke());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit AspectSnap", null, (_, _) => ExitRequested?.Invoke());

        _notifyIcon = new NotifyIcon
        {
            Icon = _trayIcon,
            Text = "AspectSnap — Fixed Aspect Ratio Capture",
            ContextMenuStrip = menu,
            Visible = true
        };

        _notifyIcon.DoubleClick += (_, _) => ToggleFrameRequested?.Invoke();
    }

    public void UpdateHotkeyLabels(string captureHotkey, string toggleHotkey)
    {
        _captureMenuItem.Text = captureHotkey == "Off"
            ? "Capture Now"
            : $"Capture Now ({captureHotkey})";
        _toggleMenuItem.Text = toggleHotkey == "Off"
            ? "Show / Hide Frame"
            : $"Show / Hide Frame ({toggleHotkey})";
    }

    public void ShowBalloon(string title, string message)
    {
        _notifyIcon.ShowBalloonTip(2500, title, message, ToolTipIcon.Info);
    }

    private static Icon CreateFrameIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);

            using var bgBrush = new SolidBrush(Color.FromArgb(24, 26, 34));
            using var framePen = new Pen(Color.FromArgb(59, 130, 246), 3.5f);
            using var cornerBrush = new SolidBrush(Color.White);

            g.FillRectangle(bgBrush, 2, 2, 28, 28);
            g.DrawRectangle(framePen, 5, 5, 22, 22);

            g.FillRectangle(cornerBrush, 3, 3, 5, 5);
            g.FillRectangle(cornerBrush, 24, 3, 5, 5);
            g.FillRectangle(cornerBrush, 3, 24, 5, 5);
            g.FillRectangle(cornerBrush, 24, 24, 5, 5);
        }

        IntPtr hIcon = bmp.GetHicon();
        try
        {
            using var temp = Icon.FromHandle(hIcon);
            return (Icon)temp.Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr hIcon);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _trayIcon.Dispose();
    }
}
