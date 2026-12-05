using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using AspectSnap.Models;
using AspectSnap.Services;
using AspectSnap.Windows;
using Button = System.Windows.Controls.Button;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MessageBox = System.Windows.MessageBox;

namespace AspectSnap;

public partial class MainWindow : Window
{
    private readonly AppSettings _settings;
    private readonly CaptureFrameWindow _frameWindow;
    private readonly DimOverlayWindow _dimWindow;
    private readonly HotkeyService _hotkeyService;
    private readonly TrayService _trayService;
    private readonly DispatcherTimer _toastTimer;
    private readonly List<(AspectRatioPreset Preset, ToggleButton Button)> _presetButtons = [];

    private AspectRatioPreset _activePreset;
    private CaptureResult? _lastCapture;
    private bool _isFrameVisible = true;
    private bool _allowExit;
    private bool _isCapturing;
    private bool _isDraggingBar;
    private bool _isSyncingPosition;
    private System.Windows.Point _barDragStartCursorDip;
    private Rect _barDragStartViewportRect;

    public MainWindow()
    {
        InitializeComponent();

        _settings = AppSettings.Load();
        _frameWindow = new CaptureFrameWindow();
        _dimWindow = new DimOverlayWindow();
        _hotkeyService = new HotkeyService();
        _trayService = new TrayService();

        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer.Stop();
            CaptureToast.Visibility = Visibility.Collapsed;
            UpdateToolbarPosition();
        };

        BuildPresetButtons();
        _activePreset = ResolveInitialPreset();

        Loaded += MainWindow_Loaded;
        Closing += MainWindow_Closing;
        PreviewKeyDown += MainWindow_PreviewKeyDown;
        MouseMove += MainWindow_MouseMove;
        MouseLeftButtonUp += MainWindow_MouseLeftButtonUp;
        SizeChanged += (_, _) => UpdateToolbarPosition();

        _frameWindow.GeometryChanged += FrameWindow_GeometryChanged;

        _hotkeyService.CaptureRequested += () => Dispatcher.InvokeAsync(CaptureNowAsync);
        _hotkeyService.ToggleVisibilityRequested += () => Dispatcher.Invoke(ToggleFrameVisibility);

        _trayService.ToggleFrameRequested += () => Dispatcher.Invoke(ToggleFrameVisibility);
        _trayService.CaptureRequested += () => Dispatcher.InvokeAsync(CaptureNowAsync);
        _trayService.OpenFolderRequested += () => Dispatcher.Invoke(OpenSaveFolder);
        _trayService.ExitRequested += () => Dispatcher.Invoke(ExitApplication);
    }

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        _frameWindow.Owner = this;
        _dimWindow.Owner = this;

        _hotkeyService.Attach(this, _settings.CaptureHotkey, _settings.ToggleVisibilityHotkey);

        // Initialize frame position & dimensions
        double initialW = Math.Max(160, _settings.FrameViewportWidth);
        double initialH = initialW / _activePreset.Ratio;

        double left = _settings.FrameLeft ?? (SystemParameters.WorkArea.Left + (SystemParameters.WorkArea.Width - initialW) / 2.0);
        double top = _settings.FrameTop ?? (SystemParameters.WorkArea.Top + (SystemParameters.WorkArea.Height - initialH) / 2.0 + 24);

        _frameWindow.AspectRatio = _activePreset.Ratio;
        _frameWindow.SetShowRuleOfThirds(_settings.ShowRuleOfThirds);
        _frameWindow.SetViewportBounds(left, top, initialW, initialH);

        if (_settings.DimOutside)
        {
            _dimWindow.Show();
            _dimWindow.UpdateHole(_frameWindow.GetViewportDipRect());
        }

        _frameWindow.Show();

        // Sync UI controls from settings
        GridToggleButton.IsChecked = _settings.ShowRuleOfThirds;
        DimToggleButton.IsChecked = _settings.DimOutside;
        AutoAnnotateToggleButton.IsChecked = _settings.OpenEditorAfterCapture;
        CopyClipboardCheck.IsChecked = _settings.CopyToClipboard;
        AutoSaveCheck.IsChecked = _settings.AutoSaveToFolder;
        AutoEditorCheck.IsChecked = _settings.OpenEditorAfterCapture;
        SaveFolderBox.Text = _settings.SaveDirectory;
        CustomWBox.Text = _settings.CustomWidthRatio.ToString("0.##");
        CustomHBox.Text = _settings.CustomHeightRatio.ToString("0.##");

        CaptureHotkeyComboBox.ItemsSource = HotkeyService.AvailableCaptureHotkeys;
        CaptureHotkeyComboBox.SelectedItem = _hotkeyService.ActiveCaptureHotkey;
        ToggleHotkeyComboBox.ItemsSource = HotkeyService.AvailableToggleHotkeys;
        ToggleHotkeyComboBox.SelectedItem = _hotkeyService.ActiveToggleHotkey;
        SyncHotkeyLabels();

        UpdatePresetButtonStates();
        UpdateDimensionReadout();
        UpdateToolbarPosition();
    }

    private void MainWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (!_allowExit)
        {
            e.Cancel = true;
            SetFrameVisible(false);
            return;
        }

        SaveCurrentSettings();
        _toastTimer.Stop();
        _hotkeyService.Dispose();
        _trayService.Dispose();
        _dimWindow.Close();
        _frameWindow.Close();
    }

    private void ExitApplication()
    {
        _allowExit = true;
        Close();
    }

    private void BuildPresetButtons()
    {
        foreach (var preset in AspectRatioPreset.Defaults)
        {
            var btn = new ToggleButton
            {
                Content = preset.Label,
                Style = (Style)FindResource("PillToggleStyle"),
                Padding = new Thickness(7, 5, 7, 5),
                FontSize = 11.5,
                Margin = new Thickness(0, 0, 2, 0),
                ToolTip = preset.Description,
                Tag = preset
            };
            btn.Click += (_, _) =>
            {
                SelectPreset(preset, isCustom: false);
                CloseAllDrawers();
            };
            RatioButtonsPanel.Children.Add(btn);
            _presetButtons.Add((preset, btn));
        }
    }

    private AspectRatioPreset ResolveInitialPreset()
    {
        if (_settings.IsCustomRatio && _settings.CustomWidthRatio > 0 && _settings.CustomHeightRatio > 0)
        {
            return new AspectRatioPreset(
                $"{_settings.CustomWidthRatio:0.##}:{_settings.CustomHeightRatio:0.##}",
                _settings.CustomWidthRatio,
                _settings.CustomHeightRatio,
                "Custom Ratio");
        }

        return AspectRatioPreset.Defaults.FirstOrDefault(p => p.Label == _settings.SelectedRatioLabel)
               ?? AspectRatioPreset.Defaults[0];
    }

    private void SelectPreset(AspectRatioPreset preset, bool isCustom)
    {
        _activePreset = preset;
        _settings.IsCustomRatio = isCustom;
        _settings.SelectedRatioLabel = preset.Label;

        UpdatePresetButtonStates();
        _frameWindow.ApplyAspectRatioPreservingCenter(preset.Ratio);
        UpdateDimensionReadout();
        UpdateToolbarPosition();
    }

    private void UpdatePresetButtonStates()
    {
        foreach (var (preset, btn) in _presetButtons)
        {
            btn.IsChecked = !_settings.IsCustomRatio && preset.Label == _activePreset.Label;
        }
        CustomRatioToggle.Content = _settings.IsCustomRatio ? _activePreset.Label : "Custom";
        CustomRatioToggle.IsChecked = _settings.IsCustomRatio || CustomRatioDrawer.Visibility == Visibility.Visible;
    }

    private void FrameWindow_GeometryChanged()
    {
        UpdateDimensionReadout();
        if (_settings.DimOutside && _dimWindow.IsVisible)
        {
            _dimWindow.UpdateHole(_frameWindow.GetViewportDipRect());
        }

        if (!_isSyncingPosition && !_isDraggingBar)
        {
            UpdateToolbarPosition();
        }
    }

    private void UpdateDimensionReadout()
    {
        if (!_frameWindow.IsLoaded) return;

        var rect = _frameWindow.GetPhysicalCaptureRect();
        SizeReadoutButton.Content = $"{rect.Width}×{rect.Height}";
        if (!TargetWidthBox.IsKeyboardFocusWithin)
        {
            TargetWidthBox.Text = rect.Width.ToString();
        }
    }

    private void UpdateToolbarPosition()
    {
        if (!_frameWindow.IsLoaded || ActualWidth <= 0 || ActualHeight <= 0) return;

        _isSyncingPosition = true;
        try
        {
            Rect vp = _frameWindow.GetViewportDipRect();
            double frameOuterTop = vp.Top - CaptureFrameWindow.FrameMargin;
            double frameOuterBottom = vp.Bottom + CaptureFrameWindow.FrameMargin;

            // Find the monitor work area containing the center of the frame.
            Rect workArea = GetMonitorWorkAreaInDip(vp.Left + vp.Width / 2.0, vp.Top + vp.Height / 2.0);

            const double gap = 6.0;
            double desiredLeft = vp.Left + (vp.Width - ActualWidth) / 2.0;
            double clampedLeft = Math.Clamp(
                desiredLeft,
                workArea.Left + 4,
                Math.Max(workArea.Left + 4, workArea.Right - ActualWidth - 4));

            // Prefer placing the bar above the capture frame; flip below if insufficient space above.
            double desiredTop = frameOuterTop - ActualHeight - gap;
            if (desiredTop < workArea.Top + 2)
            {
                double belowTop = frameOuterBottom + gap;
                desiredTop = belowTop + ActualHeight <= workArea.Bottom - 2
                    ? belowTop
                    : workArea.Top + 6;
            }

            Left = clampedLeft;
            Top = desiredTop;
        }
        finally
        {
            _isSyncingPosition = false;
        }
    }

    private Rect GetMonitorWorkAreaInDip(double dipX, double dipY)
    {
        var source = PresentationSource.FromVisual(this);
        if (source?.CompositionTarget is null)
        {
            return SystemParameters.WorkArea;
        }

        var physicalPt = source.CompositionTarget.TransformToDevice.Transform(new System.Windows.Point(dipX, dipY));
        var screen = System.Windows.Forms.Screen.FromPoint(
            new System.Drawing.Point((int)Math.Round(physicalPt.X), (int)Math.Round(physicalPt.Y)));

        var wa = screen.WorkingArea;
        var topLeft = source.CompositionTarget.TransformFromDevice.Transform(new System.Windows.Point(wa.Left, wa.Top));
        var bottomRight = source.CompositionTarget.TransformFromDevice.Transform(new System.Windows.Point(wa.Right, wa.Bottom));
        return new Rect(topLeft, bottomRight);
    }

    private void DragHandle_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_frameWindow.IsLocked) return;

        _isDraggingBar = true;
        _barDragStartCursorDip = Win32Interop.GetCursorPositionInDip(this);
        _barDragStartViewportRect = _frameWindow.GetViewportDipRect();
        CaptureMouse();
        e.Handled = true;
    }

    private void MainWindow_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_isDraggingBar || !IsMouseCaptured) return;

        var cur = Win32Interop.GetCursorPositionInDip(this);
        double dx = cur.X - _barDragStartCursorDip.X;
        double dy = cur.Y - _barDragStartCursorDip.Y;

        _frameWindow.SetViewportBounds(
            _barDragStartViewportRect.Left + dx,
            _barDragStartViewportRect.Top + dy,
            _barDragStartViewportRect.Width,
            _barDragStartViewportRect.Height);

        UpdateToolbarPosition();
    }

    private void MainWindow_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_isDraggingBar)
        {
            _isDraggingBar = false;
            if (IsMouseCaptured) ReleaseMouseCapture();
            UpdateToolbarPosition();
        }
    }

    private async void CaptureButton_Click(object sender, RoutedEventArgs e)
    {
        await CaptureNowAsync();
    }

    private async Task CaptureNowAsync()
    {
        if (_isCapturing) return;
        _isCapturing = true;

        bool wasFrameVisible = _frameWindow.IsVisible;
        bool wasDimVisible = _dimWindow.IsVisible;
        bool wasBarVisible = IsVisible;

        try
        {
            if (!wasFrameVisible)
            {
                // Still allow capturing the remembered frame region even if frame was hidden.
                _frameWindow.Show();
                _frameWindow.Opacity = 0;
            }

            Int32Rect captureRect = _frameWindow.GetPhysicalCaptureRect();

            // Hide all overlay windows so none of the frame borders or toolbar appear in the screenshot.
            _frameWindow.Hide();
            if (wasDimVisible) _dimWindow.Hide();
            if (wasBarVisible) Hide();

            await Dispatcher.Yield(DispatcherPriority.Render);
            await Task.Delay(65);

            var result = ScreenCaptureService.CaptureRegion(
                captureRect.X,
                captureRect.Y,
                captureRect.Width,
                captureRect.Height,
                _settings.CopyToClipboard,
                _settings.AutoSaveToFolder,
                _settings.SaveDirectory,
                _activePreset.Label);

            _lastCapture = result;

            if (_settings.OpenEditorAfterCapture)
            {
                OpenAnnotationEditor(result, restoreFrameVisible: wasFrameVisible);
                return;
            }

            if (wasDimVisible) _dimWindow.Show();
            if (wasFrameVisible)
            {
                _frameWindow.Opacity = 1;
                _frameWindow.Show();
                _frameWindow.FlashCaptureSuccess();
            }
            if (wasBarVisible)
            {
                Show();
                UpdateToolbarPosition();
            }

            ShowCaptureToast(result);
        }
        catch (Exception ex)
        {
            if (wasDimVisible) _dimWindow.Show();
            if (wasFrameVisible)
            {
                _frameWindow.Opacity = 1;
                _frameWindow.Show();
            }
            if (wasBarVisible) Show();

            MessageBox.Show($"Failed to capture screenshot:\n{ex.Message}", "AspectSnap",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            _isCapturing = false;
        }
    }

    private void ShowCaptureToast(CaptureResult result)
    {
        if (!IsVisible)
        {
            _trayService.ShowBalloon(
                "AspectSnap Captured",
                $"{result.Width} × {result.Height} px" +
                (result.SavedFilePath is not null ? $"\nSaved: {Path.GetFileName(result.SavedFilePath)}" : ""));
            return;
        }

        ToastThumbnail.Source = result.PreviewImage;
        ToastTitle.Text = $"Captured {result.Width} × {result.Height} px ({_activePreset.Label})";

        var statusParts = new List<string>();
        if (result.CopiedToClipboard) statusParts.Add("Copied to clipboard");
        if (result.SavedFilePath is not null) statusParts.Add($"Saved {Path.GetFileName(result.SavedFilePath)}");
        ToastSubtitle.Text = statusParts.Count > 0 ? string.Join(" • ", statusParts) : "Ready to save";

        CaptureToast.Visibility = Visibility.Visible;
        UpdateToolbarPosition();

        _toastTimer.Stop();
        _toastTimer.Start();
    }

    public void BringToFrontAndShow()
    {
        SetFrameVisible(true);
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        _frameWindow.Topmost = false;
        _frameWindow.Topmost = true;
        Topmost = false;
        Topmost = true;
        Activate();
    }

    private void ToggleFrameVisibility() => SetFrameVisible(!_isFrameVisible);

    private void SetFrameVisible(bool visible)
    {
        _isFrameVisible = visible;
        if (_isFrameVisible)
        {
            if (_settings.DimOutside) _dimWindow.Show();
            _frameWindow.Show();
            Show();
            UpdateToolbarPosition();
            Activate();
        }
        else
        {
            _dimWindow.Hide();
            _frameWindow.Hide();
            Hide();
        }
    }

    private void SwapRatioButton_Click(object sender, RoutedEventArgs e)
    {
        var swapped = _activePreset.Swapped();
        var matchingDefault = AspectRatioPreset.Defaults.FirstOrDefault(
            p => Math.Abs(p.Ratio - swapped.Ratio) < 0.0001);

        if (matchingDefault is not null)
        {
            SelectPreset(matchingDefault, isCustom: false);
        }
        else
        {
            _settings.CustomWidthRatio = swapped.WidthRatio;
            _settings.CustomHeightRatio = swapped.HeightRatio;
            CustomWBox.Text = swapped.WidthRatio.ToString("0.##");
            CustomHBox.Text = swapped.HeightRatio.ToString("0.##");
            SelectPreset(swapped, isCustom: true);
        }
    }

    private void CustomRatioToggle_Click(object sender, RoutedEventArgs e)
    {
        ToggleDrawer(CustomRatioDrawer);
        if (CustomRatioDrawer.Visibility == Visibility.Visible)
        {
            CustomWBox.Focus();
            CustomWBox.SelectAll();
        }
    }

    private void SizeReadoutButton_Click(object sender, RoutedEventArgs e)
    {
        ToggleDrawer(SizeDrawer);
        if (SizeDrawer.Visibility == Visibility.Visible)
        {
            TargetWidthBox.Focus();
            TargetWidthBox.SelectAll();
        }
    }

    private void ToggleDrawer(System.Windows.Controls.Border targetDrawer)
    {
        bool open = targetDrawer.Visibility != Visibility.Visible;
        CloseAllDrawers();
        if (open)
        {
            targetDrawer.Visibility = Visibility.Visible;
        }
        CustomRatioToggle.IsChecked = _settings.IsCustomRatio || CustomRatioDrawer.Visibility == Visibility.Visible;
        SettingsToggleButton.IsChecked = SettingsDrawer.Visibility == Visibility.Visible;
        UpdateToolbarPosition();
    }

    private void CloseAllDrawers()
    {
        CustomRatioDrawer.Visibility = Visibility.Collapsed;
        SizeDrawer.Visibility = Visibility.Collapsed;
        SettingsDrawer.Visibility = Visibility.Collapsed;
        CustomRatioToggle.IsChecked = _settings.IsCustomRatio;
        SettingsToggleButton.IsChecked = false;
        UpdateToolbarPosition();
    }

    private void ApplyCustomRatio_Click(object sender, RoutedEventArgs e) => ApplyCustomRatioFromInputs();

    private void CustomInput_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            ApplyCustomRatioFromInputs();
            e.Handled = true;
        }
    }

    private void ApplyCustomRatioFromInputs()
    {
        if (!double.TryParse(CustomWBox.Text.Trim(), out double w) ||
            !double.TryParse(CustomHBox.Text.Trim(), out double h) ||
            w <= 0 || h <= 0)
        {
            MessageBox.Show("Please enter positive numbers for both width and height ratio.",
                "Invalid Ratio", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _settings.CustomWidthRatio = w;
        _settings.CustomHeightRatio = h;
        var customPreset = new AspectRatioPreset($"{w:0.##}:{h:0.##}", w, h, "Custom Ratio");
        SelectPreset(customPreset, isCustom: true);
        CloseAllDrawers();
    }

    private void ApplyTargetWidth_Click(object sender, RoutedEventArgs e) => ApplyTargetWidthFromInput();

    private void TargetWidth_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            ApplyTargetWidthFromInput();
            e.Handled = true;
        }
    }

    private void ApplyTargetWidthFromInput()
    {
        if (!int.TryParse(TargetWidthBox.Text.Trim(), out int targetWidth) || targetWidth < 120)
        {
            MessageBox.Show("Please enter a valid pixel width (at least 120 px).",
                "Invalid Size", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        int targetHeight = Math.Max(120, (int)Math.Round(targetWidth / _activePreset.Ratio));
        _frameWindow.SetPhysicalPixelSize(targetWidth, targetHeight);
        UpdateDimensionReadout();
        UpdateToolbarPosition();
    }

    private void QuickWidthPreset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string tag && int.TryParse(tag, out int width))
        {
            TargetWidthBox.Text = width.ToString();
            ApplyTargetWidthFromInput();
            CloseAllDrawers();
        }
    }

    private void GridToggleButton_Click(object sender, RoutedEventArgs e)
    {
        bool show = GridToggleButton.IsChecked == true;
        _settings.ShowRuleOfThirds = show;
        _frameWindow.SetShowRuleOfThirds(show);
    }

    private void DimToggleButton_Click(object sender, RoutedEventArgs e)
    {
        bool dim = DimToggleButton.IsChecked == true;
        _settings.DimOutside = dim;
        if (dim)
        {
            _dimWindow.UpdateHole(_frameWindow.GetViewportDipRect());
            _dimWindow.Show();
            // Ensure CaptureFrameWindow and MainWindow stay above the dim mask.
            _frameWindow.Topmost = false;
            _frameWindow.Topmost = true;
            Topmost = false;
            Topmost = true;
        }
        else
        {
            _dimWindow.Hide();
        }
    }

    private void LockToggleButton_Click(object sender, RoutedEventArgs e)
    {
        bool locked = LockToggleButton.IsChecked == true;
        _frameWindow.IsLocked = locked;
        LockToggleButton.Content = locked ? "🔒" : "🔓";
    }

    private void AutoAnnotateToggleButton_Click(object sender, RoutedEventArgs e)
    {
        bool enabled = AutoAnnotateToggleButton.IsChecked == true;
        _settings.OpenEditorAfterCapture = enabled;
        AutoEditorCheck.IsChecked = enabled;
    }

    private void SettingsToggleButton_Click(object sender, RoutedEventArgs e)
    {
        ToggleDrawer(SettingsDrawer);
    }

    private void SettingCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        _settings.CopyToClipboard = CopyClipboardCheck.IsChecked == true;
        _settings.AutoSaveToFolder = AutoSaveCheck.IsChecked == true;
        _settings.OpenEditorAfterCapture = AutoEditorCheck.IsChecked == true;
        AutoAnnotateToggleButton.IsChecked = _settings.OpenEditorAfterCapture;
    }

    private void HotkeyComboBox_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (!IsLoaded) return;
        if (CaptureHotkeyComboBox.SelectedItem is not string capture ||
            ToggleHotkeyComboBox.SelectedItem is not string toggle)
        {
            return;
        }

        _settings.CaptureHotkey = capture;
        _settings.ToggleVisibilityHotkey = toggle;
        _hotkeyService.ApplyHotkeys(capture, toggle);
        SyncHotkeyLabels();
    }

    private void SyncHotkeyLabels()
    {
        string capture = _hotkeyService.ActiveCaptureHotkey;
        string toggle = _hotkeyService.ActiveToggleHotkey;

        CaptureButton.ToolTip = capture == "Off"
            ? "Capture inside frame (Global hotkey disabled)"
            : $"Capture inside frame (Global hotkey: {capture})";
        CloseButton.ToolTip = toggle == "Off"
            ? "Minimize to tray (Right-click tray icon to Exit)"
            : $"Minimize to tray ({toggle} to show/hide, right-click tray icon to Exit)";

        _trayService.UpdateHotkeyLabels(capture, toggle);
    }

    private void BrowseFolder_Click(object sender, RoutedEventArgs e)
    {
        using var dialog = new System.Windows.Forms.FolderBrowserDialog
        {
            Description = "Choose folder to auto-save AspectSnap screenshots",
            SelectedPath = Directory.Exists(_settings.SaveDirectory)
                ? _settings.SaveDirectory
                : AppSettings.GetDefaultSaveDirectory(),
            UseDescriptionForTitle = true
        };

        if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK &&
            !string.IsNullOrWhiteSpace(dialog.SelectedPath))
        {
            _settings.SaveDirectory = dialog.SelectedPath;
            SaveFolderBox.Text = dialog.SelectedPath;
        }
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e) => OpenSaveFolder();

    private void OpenSaveFolder()
    {
        try
        {
            Directory.CreateDirectory(_settings.SaveDirectory);
            Process.Start(new ProcessStartInfo
            {
                FileName = _settings.SaveDirectory,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not open folder:\n{ex.Message}", "AspectSnap",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void AnnotateLastCapture_Click(object sender, RoutedEventArgs e)
    {
        if (_lastCapture is null) return;
        OpenAnnotationEditor(_lastCapture, restoreFrameVisible: _isFrameVisible);
    }

    private void OpenAnnotationEditor(CaptureResult capture, bool restoreFrameVisible)
    {
        _toastTimer.Stop();
        CaptureToast.Visibility = Visibility.Collapsed;

        // Temporarily hide topmost overlay windows so they don't float over the editor.
        _dimWindow.Hide();
        _frameWindow.Hide();
        Hide();

        var editor = new AnnotationWindow(
            capture.PreviewImage,
            _settings.SaveDirectory,
            _activePreset.Label,
            (annotatedBitmap, savedPath) =>
            {
                _lastCapture = capture with
                {
                    PreviewImage = annotatedBitmap,
                    SavedFilePath = savedPath ?? capture.SavedFilePath,
                    CopiedToClipboard = true
                };
            });

        editor.Closed += (_, _) =>
        {
            _frameWindow.Opacity = 1;
            if (restoreFrameVisible)
            {
                SetFrameVisible(true);
            }
        };

        editor.Show();
        editor.Activate();
    }

    private void SaveAsLastCapture_Click(object sender, RoutedEventArgs e)
    {
        if (_lastCapture is null) return;

        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "PNG Image (*.png)|*.png",
            DefaultExt = ".png",
            FileName = $"AspectSnap_{_activePreset.Label.Replace(':', 'x')}_{DateTime.Now:yyyyMMdd_HHmmss}.png",
            InitialDirectory = Directory.Exists(_settings.SaveDirectory)
                ? _settings.SaveDirectory
                : Environment.GetFolderPath(Environment.SpecialFolder.MyPictures)
        };

        if (dlg.ShowDialog() == true)
        {
            ScreenCaptureService.SaveBitmapSourceAsPng(_lastCapture.PreviewImage, dlg.FileName);
            ToastSubtitle.Text = $"Saved to {Path.GetFileName(dlg.FileName)}";
        }
    }

    private void DismissToast_Click(object sender, RoutedEventArgs e)
    {
        _toastTimer.Stop();
        CaptureToast.Visibility = Visibility.Collapsed;
        UpdateToolbarPosition();
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => SetFrameVisible(false);

    private async void MainWindow_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.FocusedElement is System.Windows.Controls.TextBox) return;

        double step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 10.0 : 1.0;

        if (!_frameWindow.IsLocked)
        {
            Rect vp = _frameWindow.GetViewportDipRect();
            switch (e.Key)
            {
                case Key.Left:
                    _frameWindow.SetViewportBounds(vp.Left - step, vp.Top, vp.Width, vp.Height);
                    e.Handled = true;
                    return;
                case Key.Right:
                    _frameWindow.SetViewportBounds(vp.Left + step, vp.Top, vp.Width, vp.Height);
                    e.Handled = true;
                    return;
                case Key.Up:
                    _frameWindow.SetViewportBounds(vp.Left, vp.Top - step, vp.Width, vp.Height);
                    e.Handled = true;
                    return;
                case Key.Down:
                    _frameWindow.SetViewportBounds(vp.Left, vp.Top + step, vp.Width, vp.Height);
                    e.Handled = true;
                    return;
            }
        }

        if (e.Key is Key.Enter or Key.Space)
        {
            e.Handled = true;
            await CaptureNowAsync();
        }
    }

    private void SaveCurrentSettings()
    {
        var vp = _frameWindow.GetViewportDipRect();
        _settings.FrameViewportWidth = vp.Width;
        _settings.FrameViewportHeight = vp.Height;
        _settings.FrameLeft = vp.Left;
        _settings.FrameTop = vp.Top;
        _settings.Save();
    }
}
