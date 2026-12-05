using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using AspectSnap.Models;
using AspectSnap.Services;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using Cursors = System.Windows.Input.Cursors;
using Image = System.Windows.Controls.Image;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MessageBox = System.Windows.MessageBox;
using Point = System.Windows.Point;
using Rectangle = System.Windows.Shapes.Rectangle;

namespace AspectSnap.Windows;

public partial class AnnotationWindow : Window
{
    private static readonly Color[] PaletteColors =
    [
        Color.FromRgb(239, 68, 68),   // Red
        Color.FromRgb(249, 115, 22),  // Orange
        Color.FromRgb(250, 204, 21),  // Yellow
        Color.FromRgb(34, 197, 94),   // Green
        Color.FromRgb(59, 130, 246),  // Blue
        Color.FromRgb(168, 85, 247),  // Purple
        Color.FromRgb(255, 255, 255), // White
        Color.FromRgb(17, 24, 39)     // Dark
    ];

    private readonly BitmapSource _baseBitmap;
    private readonly string _saveDirectory;
    private readonly string _ratioLabel;
    private readonly Action<BitmapSource, string?>? _onExported;

    private readonly Stack<IAnnotationAction> _undoStack = new();
    private readonly Stack<IAnnotationAction> _redoStack = new();
    private readonly Dictionary<AnnotationTool, ToggleButton> _toolButtons = new();
    private readonly List<ToggleButton> _swatchButtons = [];

    private AnnotationTool _activeTool = AnnotationTool.Arrow;
    private Color _activeColor = PaletteColors[0];
    private double _strokeThickness = 4.0;
    private double _zoom = 1.0;
    private int _nextStepNumber = 1;

    private bool _isDrawing;
    private Point _dragStart;
    private UIElement? _previewElement;
    private Polyline? _activePolyline;

    private UIElement? _selectedElement;
    private Rectangle? _selectionOutline;
    private bool _isMovingSelected;
    private Point _moveStartCursor;
    private double _moveStartLeft;
    private double _moveStartTop;

    private System.Windows.Controls.TextBox? _activeTextBox;
    private Point _activeTextPoint;

    public AnnotationWindow(
        BitmapSource baseBitmap,
        string saveDirectory,
        string ratioLabel,
        Action<BitmapSource, string?>? onExported = null)
    {
        InitializeComponent();

        _baseBitmap = baseBitmap;
        _saveDirectory = saveDirectory;
        _ratioLabel = ratioLabel;
        _onExported = onExported;

        BaseScreenshotImage.Source = _baseBitmap;
        ExportGrid.Width = _baseBitmap.PixelWidth;
        ExportGrid.Height = _baseBitmap.PixelHeight;
        AnnotationCanvas.Width = _baseBitmap.PixelWidth;
        AnnotationCanvas.Height = _baseBitmap.PixelHeight;
        ImageSizeText.Text = $"{_baseBitmap.PixelWidth} × {_baseBitmap.PixelHeight} px ({_ratioLabel})";

        MapToolButtons();
        BuildColorSwatches();
        SelectTool(AnnotationTool.Arrow);
        UpdateSizeButtons(4.0);
        UpdateUndoRedoState();

        Loaded += (_, _) => FitToWindow();
        PreviewKeyDown += AnnotationWindow_PreviewKeyDown;
    }

    private void MapToolButtons()
    {
        _toolButtons[AnnotationTool.Select] = ToolSelectBtn;
        _toolButtons[AnnotationTool.Pen] = ToolPenBtn;
        _toolButtons[AnnotationTool.Highlighter] = ToolHighlighterBtn;
        _toolButtons[AnnotationTool.Line] = ToolLineBtn;
        _toolButtons[AnnotationTool.Arrow] = ToolArrowBtn;
        _toolButtons[AnnotationTool.DoubleArrow] = ToolDoubleArrowBtn;
        _toolButtons[AnnotationTool.Rectangle] = ToolRectBtn;
        _toolButtons[AnnotationTool.Ellipse] = ToolEllipseBtn;
        _toolButtons[AnnotationTool.Text] = ToolTextBtn;
        _toolButtons[AnnotationTool.Step] = ToolStepBtn;
        _toolButtons[AnnotationTool.Pixelate] = ToolPixelateBtn;
    }

    private void BuildColorSwatches()
    {
        foreach (var color in PaletteColors)
        {
            var swatch = new ToggleButton
            {
                Width = 20,
                Height = 20,
                Margin = new Thickness(0, 0, 4, 0),
                Cursor = Cursors.Hand,
                Tag = color,
                FocusVisualStyle = null,
                IsChecked = color == _activeColor
            };

            var template = new ControlTemplate(typeof(ToggleButton));
            var outer = new FrameworkElementFactory(typeof(Border));
            outer.Name = "Ring";
            outer.SetValue(Border.CornerRadiusProperty, new CornerRadius(10));
            outer.SetValue(Border.BorderThicknessProperty, new Thickness(2));
            outer.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
            outer.SetValue(Border.PaddingProperty, new Thickness(2));

            var inner = new FrameworkElementFactory(typeof(Ellipse));
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            inner.SetValue(Shape.FillProperty, brush);
            inner.SetValue(Shape.StrokeProperty, new SolidColorBrush(Color.FromRgb(75, 85, 99)));
            inner.SetValue(Shape.StrokeThicknessProperty, 1.0);
            outer.AppendChild(inner);
            template.VisualTree = outer;

            var checkedTrigger = new Trigger { Property = ToggleButton.IsCheckedProperty, Value = true };
            checkedTrigger.Setters.Add(new Setter(Border.BorderBrushProperty, Brushes.White, "Ring"));
            template.Triggers.Add(checkedTrigger);

            swatch.Template = template;
            swatch.Click += (_, _) =>
            {
                _activeColor = color;
                foreach (var btn in _swatchButtons)
                {
                    btn.IsChecked = btn == swatch;
                }
            };

            _swatchButtons.Add(swatch);
            ColorSwatchesPanel.Children.Add(swatch);
        }
    }

    private void SelectTool(AnnotationTool tool)
    {
        CommitActiveTextBox();
        if (tool != AnnotationTool.Select)
        {
            ClearSelection();
        }

        _activeTool = tool;

        // If switching to Highlighter while dark/white is chosen, switch to bright yellow automatically.
        if (tool == AnnotationTool.Highlighter &&
            (_activeColor == PaletteColors[6] || _activeColor == PaletteColors[7]))
        {
            _activeColor = PaletteColors[2];
            foreach (var btn in _swatchButtons)
            {
                btn.IsChecked = btn.Tag is Color c && c == _activeColor;
            }
        }

        foreach (var (t, btn) in _toolButtons)
        {
            btn.IsChecked = t == tool;
        }

        AnnotationCanvas.Cursor = tool switch
        {
            AnnotationTool.Select => Cursors.Arrow,
            AnnotationTool.Text => Cursors.IBeam,
            _ => Cursors.Cross
        };

        StatusText.Text = tool switch
        {
            AnnotationTool.Select => "Select: Click an annotation to move it, or press Delete to remove",
            AnnotationTool.Pen => "Draw: Click and drag to sketch freehand",
            AnnotationTool.Highlighter => "Highlighter: Drag to highlight text or areas",
            AnnotationTool.Line => "Line: Drag to draw a line (hold Shift to snap 45°)",
            AnnotationTool.Arrow => "Arrow: Drag to point (hold Shift to snap 45°)",
            AnnotationTool.DoubleArrow => "Double Arrow: Drag to measure or connect two points (hold Shift to snap 45°)",
            AnnotationTool.Rectangle => "Box: Drag to frame an area (hold Shift for a square)",
            AnnotationTool.Ellipse => "Circle: Drag to circle an area (hold Shift for a perfect circle)",
            AnnotationTool.Text => "Text: Click anywhere to type a note (Enter commits, Shift+Enter new line)",
            AnnotationTool.Step => $"Step Counter: Click to place badge #{_nextStepNumber}",
            AnnotationTool.Pixelate => "Blur / Redact: Drag over sensitive details to pixelate",
            _ => "Ready"
        };
    }

    private void ToolButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is ToggleButton btn && btn.Tag is string tag && Enum.TryParse<AnnotationTool>(tag, out var tool))
        {
            SelectTool(tool);
        }
    }

    private void SizeBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is ToggleButton btn && btn.Tag is string tag && double.TryParse(tag, out double size))
        {
            UpdateSizeButtons(size);
        }
    }

    private void UpdateSizeButtons(double size)
    {
        _strokeThickness = size;
        SizeSBtn.IsChecked = Math.Abs(size - 2) < 0.1;
        SizeMBtn.IsChecked = Math.Abs(size - 4) < 0.1;
        SizeLBtn.IsChecked = Math.Abs(size - 7) < 0.1;
        SizeXLBtn.IsChecked = Math.Abs(size - 11) < 0.1;
    }

    private void ResetStepBtn_Click(object sender, RoutedEventArgs e)
    {
        _nextStepNumber = 1;
        if (_activeTool == AnnotationTool.Step)
        {
            StatusText.Text = $"Step Counter: Click to place badge #{_nextStepNumber}";
        }
        else
        {
            StatusText.Text = "Step badge counter reset to #1";
        }
    }

    private void AnnotationCanvas_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        Point pos = ClampToCanvas(e.GetPosition(AnnotationCanvas));

        if (_activeTextBox is not null)
        {
            CommitActiveTextBox();
            return;
        }

        if (_activeTool == AnnotationTool.Select)
        {
            HandleSelectMouseDown(pos, e.OriginalSource as DependencyObject);
            return;
        }

        if (_activeTool == AnnotationTool.Text)
        {
            StartInlineTextBox(pos);
            e.Handled = true;
            return;
        }

        if (_activeTool == AnnotationTool.Step)
        {
            PlaceStepBadge(pos);
            e.Handled = true;
            return;
        }

        _isDrawing = true;
        _dragStart = pos;
        AnnotationCanvas.CaptureMouse();

        if (_activeTool is AnnotationTool.Pen or AnnotationTool.Highlighter)
        {
            bool isHighlighter = _activeTool == AnnotationTool.Highlighter;
            var brush = CreateActiveBrush(isHighlighter ? 0.38 : 1.0);
            _activePolyline = new Polyline
            {
                Stroke = brush,
                StrokeThickness = isHighlighter ? Math.Max(14, _strokeThickness * 4.0) : _strokeThickness,
                StrokeLineJoin = PenLineJoin.Round,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                Tag = new AnnotationMetadata { Tool = _activeTool }
            };
            _activePolyline.Points.Add(pos);
            Canvas.SetLeft(_activePolyline, 0);
            Canvas.SetTop(_activePolyline, 0);
            AnnotationCanvas.Children.Add(_activePolyline);
            _previewElement = _activePolyline;
        }
        else if (_activeTool is AnnotationTool.Rectangle or AnnotationTool.Ellipse or AnnotationTool.Pixelate)
        {
            Shape previewShape = _activeTool == AnnotationTool.Ellipse
                ? new Ellipse()
                : new Rectangle { RadiusX = 2, RadiusY = 2 };

            if (_activeTool == AnnotationTool.Pixelate)
            {
                previewShape.Stroke = Brushes.White;
                previewShape.StrokeThickness = 1.5;
                previewShape.StrokeDashArray = [4, 3];
                previewShape.Fill = new SolidColorBrush(Color.FromArgb(45, 59, 130, 246));
            }
            else
            {
                previewShape.Stroke = CreateActiveBrush();
                previewShape.StrokeThickness = _strokeThickness;
                previewShape.Fill = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
            }

            Canvas.SetLeft(previewShape, pos.X);
            Canvas.SetTop(previewShape, pos.Y);
            previewShape.Width = 1;
            previewShape.Height = 1;
            AnnotationCanvas.Children.Add(previewShape);
            _previewElement = previewShape;
        }
        else if (_activeTool is AnnotationTool.Line or AnnotationTool.Arrow or AnnotationTool.DoubleArrow)
        {
            var arrowCanvas = BuildLineOrArrowVisual(pos, pos, _activeTool, CreateActiveBrush(), _strokeThickness);
            Canvas.SetLeft(arrowCanvas, 0);
            Canvas.SetTop(arrowCanvas, 0);
            AnnotationCanvas.Children.Add(arrowCanvas);
            _previewElement = arrowCanvas;
        }

        e.Handled = true;
    }

    private void AnnotationCanvas_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        Point pos = ClampToCanvas(e.GetPosition(AnnotationCanvas));

        if (_isMovingSelected && _selectedElement is not null && AnnotationCanvas.IsMouseCaptured)
        {
            double dx = pos.X - _moveStartCursor.X;
            double dy = pos.Y - _moveStartCursor.Y;
            Canvas.SetLeft(_selectedElement, _moveStartLeft + dx);
            Canvas.SetTop(_selectedElement, _moveStartTop + dy);
            RefreshSelectionOutline();
            return;
        }

        if (!_isDrawing || !AnnotationCanvas.IsMouseCaptured) return;

        bool shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);

        if (_activeTool is AnnotationTool.Pen or AnnotationTool.Highlighter)
        {
            if (_activePolyline is not null)
            {
                Point last = _activePolyline.Points[^1];
                if ((pos - last).Length >= 2.0)
                {
                    _activePolyline.Points.Add(pos);
                }
            }
            return;
        }

        if (_activeTool is AnnotationTool.Rectangle or AnnotationTool.Ellipse or AnnotationTool.Pixelate)
        {
            if (_previewElement is Shape shape)
            {
                var rect = ComputeDragRect(_dragStart, pos, lockSquare: shift);
                Canvas.SetLeft(shape, rect.X);
                Canvas.SetTop(shape, rect.Y);
                shape.Width = rect.Width;
                shape.Height = rect.Height;
            }
            return;
        }

        if (_activeTool is AnnotationTool.Line or AnnotationTool.Arrow or AnnotationTool.DoubleArrow)
        {
            Point end = shift ? SnapAngle(_dragStart, pos) : pos;
            if (_previewElement is not null)
            {
                AnnotationCanvas.Children.Remove(_previewElement);
            }
            var updated = BuildLineOrArrowVisual(_dragStart, end, _activeTool, CreateActiveBrush(), _strokeThickness);
            Canvas.SetLeft(updated, 0);
            Canvas.SetTop(updated, 0);
            AnnotationCanvas.Children.Add(updated);
            _previewElement = updated;
        }
    }

    private void AnnotationCanvas_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        Point pos = ClampToCanvas(e.GetPosition(AnnotationCanvas));

        if (_isMovingSelected)
        {
            _isMovingSelected = false;
            if (AnnotationCanvas.IsMouseCaptured) AnnotationCanvas.ReleaseMouseCapture();

            if (_selectedElement is not null)
            {
                double newLeft = Canvas.GetLeft(_selectedElement);
                double newTop = Canvas.GetTop(_selectedElement);
                if (Math.Abs(newLeft - _moveStartLeft) > 0.5 || Math.Abs(newTop - _moveStartTop) > 0.5)
                {
                    var elem = _selectedElement;
                    Action? afterMove = null;
                    if (elem is Image img && img.Tag is AnnotationMetadata meta && meta.Tool == AnnotationTool.Pixelate)
                    {
                        afterMove = () => UpdatePixelateImage(img, meta);
                        afterMove();
                    }

                    PushUndoAction(new MoveElementAction(elem, _moveStartLeft, _moveStartTop, newLeft, newTop, () =>
                    {
                        afterMove?.Invoke();
                        RefreshSelectionOutline();
                    }));
                }
                RefreshSelectionOutline();
            }
            return;
        }

        if (!_isDrawing) return;
        _isDrawing = false;
        if (AnnotationCanvas.IsMouseCaptured) AnnotationCanvas.ReleaseMouseCapture();

        bool shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);

        if (_activeTool is AnnotationTool.Pen or AnnotationTool.Highlighter)
        {
            if (_activePolyline is not null)
            {
                if (_activePolyline.Points.Count < 2)
                {
                    // Single click dot
                    _activePolyline.Points.Add(new Point(pos.X + 0.5, pos.Y + 0.5));
                }
                AnnotationCanvas.Children.Remove(_activePolyline);
                CommitNewElement(_activePolyline);
            }
            _activePolyline = null;
            _previewElement = null;
            return;
        }

        if (_activeTool is AnnotationTool.Rectangle or AnnotationTool.Ellipse)
        {
            if (_previewElement is Shape shape)
            {
                AnnotationCanvas.Children.Remove(shape);
                if (shape.Width >= 4 && shape.Height >= 4)
                {
                    shape.Tag = new AnnotationMetadata
                    {
                        Tool = _activeTool,
                        Width = shape.Width,
                        Height = shape.Height
                    };
                    CommitNewElement(shape);
                }
            }
            _previewElement = null;
            return;
        }

        if (_activeTool == AnnotationTool.Pixelate)
        {
            if (_previewElement is Shape preview)
            {
                AnnotationCanvas.Children.Remove(preview);
                var rect = ComputeDragRect(_dragStart, pos, lockSquare: shift);
                if (rect.Width >= 6 && rect.Height >= 6)
                {
                    var meta = new AnnotationMetadata
                    {
                        Tool = AnnotationTool.Pixelate,
                        Width = rect.Width,
                        Height = rect.Height
                    };
                    var mosaicImage = new Image
                    {
                        Width = rect.Width,
                        Height = rect.Height,
                        Stretch = Stretch.Fill,
                        Tag = meta
                    };
                    Canvas.SetLeft(mosaicImage, rect.X);
                    Canvas.SetTop(mosaicImage, rect.Y);
                    UpdatePixelateImage(mosaicImage, meta);
                    CommitNewElement(mosaicImage);
                }
            }
            _previewElement = null;
            return;
        }

        if (_activeTool is AnnotationTool.Line or AnnotationTool.Arrow or AnnotationTool.DoubleArrow)
        {
            if (_previewElement is not null)
            {
                AnnotationCanvas.Children.Remove(_previewElement);
            }
            Point end = shift ? SnapAngle(_dragStart, pos) : pos;
            if ((end - _dragStart).Length >= 4)
            {
                var finalVisual = BuildLineOrArrowVisual(_dragStart, end, _activeTool, CreateActiveBrush(), _strokeThickness);
                Canvas.SetLeft(finalVisual, 0);
                Canvas.SetTop(finalVisual, 0);
                CommitNewElement(finalVisual);
            }
            _previewElement = null;
        }
    }

    private void HandleSelectMouseDown(Point pos, DependencyObject? hitSource)
    {
        UIElement? clicked = FindCanvasDirectChild(hitSource);
        if (clicked is null || clicked == _selectionOutline)
        {
            ClearSelection();
            return;
        }

        SelectElement(clicked);
        _isMovingSelected = true;
        _moveStartCursor = pos;
        _moveStartLeft = double.IsNaN(Canvas.GetLeft(clicked)) ? 0 : Canvas.GetLeft(clicked);
        _moveStartTop = double.IsNaN(Canvas.GetTop(clicked)) ? 0 : Canvas.GetTop(clicked);
        AnnotationCanvas.CaptureMouse();
    }

    private UIElement? FindCanvasDirectChild(DependencyObject? current)
    {
        while (current is not null && current != AnnotationCanvas)
        {
            var parent = VisualTreeHelper.GetParent(current);
            if (parent == AnnotationCanvas && current is UIElement elem)
            {
                return elem;
            }
            current = parent;
        }
        return null;
    }

    private void SelectElement(UIElement element)
    {
        _selectedElement = element;
        RefreshSelectionOutline();
        DeleteSelectedBtn.IsEnabled = true;
    }

    private void ClearSelection()
    {
        _selectedElement = null;
        if (_selectionOutline is not null)
        {
            AnnotationCanvas.Children.Remove(_selectionOutline);
            _selectionOutline = null;
        }
        DeleteSelectedBtn.IsEnabled = false;
    }

    private void RefreshSelectionOutline()
    {
        if (_selectedElement is null || !AnnotationCanvas.Children.Contains(_selectedElement))
        {
            ClearSelection();
            return;
        }

        Rect bounds = VisualTreeHelper.GetDescendantBounds(_selectedElement);
        if (bounds.IsEmpty) return;

        double left = double.IsNaN(Canvas.GetLeft(_selectedElement)) ? 0 : Canvas.GetLeft(_selectedElement);
        double top = double.IsNaN(Canvas.GetTop(_selectedElement)) ? 0 : Canvas.GetTop(_selectedElement);

        if (_selectionOutline is null)
        {
            _selectionOutline = new Rectangle
            {
                Stroke = new SolidColorBrush(Color.FromRgb(96, 165, 250)),
                StrokeThickness = 1.5,
                StrokeDashArray = [4, 3],
                IsHitTestVisible = false
            };
            AnnotationCanvas.Children.Add(_selectionOutline);
        }

        Canvas.SetLeft(_selectionOutline, left + bounds.Left - 4);
        Canvas.SetTop(_selectionOutline, top + bounds.Top - 4);
        _selectionOutline.Width = Math.Max(8, bounds.Width + 8);
        _selectionOutline.Height = Math.Max(8, bounds.Height + 8);
    }

    private void StartInlineTextBox(Point pos)
    {
        bool useBg = TextBgToggle.IsChecked == true;
        double fontSize = GetTextFontSize();

        var tb = new System.Windows.Controls.TextBox
        {
            MinWidth = 90,
            FontSize = fontSize,
            FontWeight = FontWeights.SemiBold,
            Foreground = CreateActiveBrush(),
            Background = useBg ? new SolidColorBrush(Color.FromArgb(210, 15, 23, 42)) : Brushes.Transparent,
            BorderBrush = new SolidColorBrush(Color.FromRgb(96, 165, 250)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(6, 3, 6, 3),
            AcceptsReturn = true,
            CaretBrush = Brushes.White
        };

        Canvas.SetLeft(tb, pos.X);
        Canvas.SetTop(tb, pos.Y);
        AnnotationCanvas.Children.Add(tb);

        _activeTextBox = tb;
        _activeTextPoint = pos;

        tb.PreviewKeyDown += (_, args) =>
        {
            if (args.Key == Key.Enter && !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
            {
                args.Handled = true;
                CommitActiveTextBox();
            }
            else if (args.Key == Key.Escape)
            {
                args.Handled = true;
                CancelActiveTextBox();
            }
        };

        tb.LostKeyboardFocus += (_, _) => CommitActiveTextBox();
        tb.Focus();
    }

    private void CommitActiveTextBox()
    {
        if (_activeTextBox is null) return;
        var tb = _activeTextBox;
        _activeTextBox = null;

        string text = tb.Text.TrimEnd();
        AnnotationCanvas.Children.Remove(tb);

        if (string.IsNullOrWhiteSpace(text)) return;

        bool useBg = TextBgToggle.IsChecked == true;
        var label = new TextBlock
        {
            Text = text,
            FontSize = tb.FontSize,
            FontWeight = FontWeights.SemiBold,
            Foreground = tb.Foreground
        };

        if (!useBg)
        {
            label.Effect = new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 4,
                ShadowDepth = 1,
                Opacity = 0.85
            };
        }

        var container = new Border
        {
            Background = useBg ? new SolidColorBrush(Color.FromArgb(210, 15, 23, 42)) : Brushes.Transparent,
            CornerRadius = new CornerRadius(5),
            Padding = useBg ? new Thickness(7, 3, 7, 3) : new Thickness(2),
            Child = label,
            Tag = new AnnotationMetadata { Tool = AnnotationTool.Text }
        };

        Canvas.SetLeft(container, _activeTextPoint.X);
        Canvas.SetTop(container, _activeTextPoint.Y);
        CommitNewElement(container);
    }

    private void CancelActiveTextBox()
    {
        if (_activeTextBox is null) return;
        AnnotationCanvas.Children.Remove(_activeTextBox);
        _activeTextBox = null;
    }

    private void PlaceStepBadge(Point pos)
    {
        double diameter = 20 + _strokeThickness * 2.2;
        int num = _nextStepNumber++;

        var badge = new Border
        {
            Width = diameter,
            Height = diameter,
            CornerRadius = new CornerRadius(diameter / 2.0),
            Background = CreateActiveBrush(),
            BorderBrush = Brushes.White,
            BorderThickness = new Thickness(2),
            Tag = new AnnotationMetadata { Tool = AnnotationTool.Step, StepNumber = num },
            Effect = new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 5,
                ShadowDepth = 1,
                Opacity = 0.65
            },
            Child = new TextBlock
            {
                Text = num.ToString(),
                Foreground = _activeColor == PaletteColors[6] || _activeColor == PaletteColors[2]
                    ? new SolidColorBrush(Color.FromRgb(17, 24, 39))
                    : Brushes.White,
                FontWeight = FontWeights.Bold,
                FontSize = Math.Max(12, diameter * 0.48),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };

        Canvas.SetLeft(badge, pos.X - diameter / 2.0);
        Canvas.SetTop(badge, pos.Y - diameter / 2.0);
        CommitNewElement(badge);
        StatusText.Text = $"Step Counter: Click to place badge #{_nextStepNumber}";
    }

    private Canvas BuildLineOrArrowVisual(Point p1, Point p2, AnnotationTool tool, Brush brush, double thickness)
    {
        var container = new Canvas
        {
            Tag = new AnnotationMetadata { Tool = tool }
        };

        Vector dir = p2 - p1;
        double length = dir.Length;
        double headLength = Math.Max(12.0, thickness * 3.4);
        double headHalfWidth = headLength * 0.46;

        Point lineStart = p1;
        Point lineEnd = p2;

        if (length > 1.0)
        {
            Vector unit = dir / length;
            double trim = Math.Min(length * 0.35, headLength * 0.55);
            if (tool is AnnotationTool.Arrow or AnnotationTool.DoubleArrow)
            {
                lineEnd = p2 - unit * trim;
            }
            if (tool == AnnotationTool.DoubleArrow)
            {
                lineStart = p1 + unit * trim;
            }
        }

        // Invisible wide hit-test line so thin arrows/lines are easy to click in Select mode.
        var hitLine = new Line
        {
            X1 = p1.X,
            Y1 = p1.Y,
            X2 = p2.X,
            Y2 = p2.Y,
            Stroke = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)),
            StrokeThickness = Math.Max(16, thickness + 12),
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round
        };
        container.Children.Add(hitLine);

        var shaft = new Line
        {
            X1 = lineStart.X,
            Y1 = lineStart.Y,
            X2 = lineEnd.X,
            Y2 = lineEnd.Y,
            Stroke = brush,
            StrokeThickness = thickness,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round
        };
        container.Children.Add(shaft);

        if (length >= 4.0)
        {
            if (tool is AnnotationTool.Arrow or AnnotationTool.DoubleArrow)
            {
                container.Children.Add(CreateArrowHead(p1, p2, brush, headLength, headHalfWidth));
            }
            if (tool == AnnotationTool.DoubleArrow)
            {
                container.Children.Add(CreateArrowHead(p2, p1, brush, headLength, headHalfWidth));
            }
        }

        return container;
    }

    private static Polygon CreateArrowHead(Point from, Point tip, Brush brush, double headLen, double halfWidth)
    {
        Vector unit = tip - from;
        unit.Normalize();
        Vector perp = new(-unit.Y, unit.X);

        Point baseCenter = tip - unit * headLen;
        Point notchCenter = tip - unit * (headLen * 0.72);
        Point leftWing = baseCenter + perp * halfWidth;
        Point rightWing = baseCenter - perp * halfWidth;

        return new Polygon
        {
            Fill = brush,
            Points = [tip, leftWing, notchCenter, rightWing]
        };
    }

    private void UpdatePixelateImage(Image image, AnnotationMetadata meta)
    {
        double left = double.IsNaN(Canvas.GetLeft(image)) ? 0 : Canvas.GetLeft(image);
        double top = double.IsNaN(Canvas.GetTop(image)) ? 0 : Canvas.GetTop(image);
        int x = (int)Math.Round(left);
        int y = (int)Math.Round(top);
        int w = Math.Max(1, (int)Math.Round(meta.Width));
        int h = Math.Max(1, (int)Math.Round(meta.Height));

        int blockSize = (int)Math.Clamp(Math.Round(_strokeThickness * 2.5), 8, 22);
        image.Source = PixelateHelper.CreatePixelatedRegion(_baseBitmap, new Int32Rect(x, y, w, h), blockSize);
    }

    private void CommitNewElement(UIElement element)
    {
        var action = new AddElementAction(AnnotationCanvas, element);
        action.Redo();
        PushUndoAction(action);
    }

    private void PushUndoAction(IAnnotationAction action)
    {
        _undoStack.Push(action);
        _redoStack.Clear();
        UpdateUndoRedoState();
    }

    private void UndoBtn_Click(object sender, RoutedEventArgs e) => Undo();
    private void RedoBtn_Click(object sender, RoutedEventArgs e) => Redo();

    private void Undo()
    {
        CommitActiveTextBox();
        if (_undoStack.Count == 0) return;

        var action = _undoStack.Pop();
        action.Undo();
        _redoStack.Push(action);
        RefreshSelectionOutline();
        UpdateUndoRedoState();
    }

    private void Redo()
    {
        CommitActiveTextBox();
        if (_redoStack.Count == 0) return;

        var action = _redoStack.Pop();
        action.Redo();
        _undoStack.Push(action);
        RefreshSelectionOutline();
        UpdateUndoRedoState();
    }

    private void DeleteSelectedBtn_Click(object sender, RoutedEventArgs e) => DeleteSelected();

    private void DeleteSelected()
    {
        if (_selectedElement is null) return;
        var elem = _selectedElement;
        ClearSelection();

        int idx = AnnotationCanvas.Children.IndexOf(elem);
        if (idx >= 0)
        {
            var action = new RemoveElementAction(AnnotationCanvas, elem, idx);
            action.Redo();
            PushUndoAction(action);
        }
    }

    private void ClearAllBtn_Click(object sender, RoutedEventArgs e)
    {
        CommitActiveTextBox();
        ClearSelection();

        if (AnnotationCanvas.Children.Count == 0) return;
        var snapshot = AnnotationCanvas.Children.Cast<UIElement>().ToList();
        var action = new ClearElementsAction(AnnotationCanvas, snapshot);
        action.Redo();
        PushUndoAction(action);
        _nextStepNumber = 1;
    }

    private void UpdateUndoRedoState()
    {
        UndoBtn.IsEnabled = _undoStack.Count > 0;
        RedoBtn.IsEnabled = _redoStack.Count > 0;
        DeleteSelectedBtn.IsEnabled = _selectedElement is not null;
    }

    private BitmapSource RenderAnnotatedBitmap()
    {
        CommitActiveTextBox();
        var prevSelected = _selectedElement;
        ClearSelection();

        int width = _baseBitmap.PixelWidth;
        int height = _baseBitmap.PixelHeight;

        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            var brush = new VisualBrush(ExportGrid)
            {
                Stretch = Stretch.None,
                AlignmentX = AlignmentX.Left,
                AlignmentY = AlignmentY.Top
            };
            dc.DrawRectangle(brush, null, new Rect(0, 0, width, height));
        }

        var rtb = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(visual);
        rtb.Freeze();

        if (prevSelected is not null && AnnotationCanvas.Children.Contains(prevSelected))
        {
            SelectElement(prevSelected);
        }

        return rtb;
    }

    private void CopyBtn_Click(object sender, RoutedEventArgs e) => CopyToClipboard();

    private void CopyToClipboard()
    {
        var bmp = RenderAnnotatedBitmap();
        System.Windows.Clipboard.SetImage(bmp);
        _onExported?.Invoke(bmp, null);
        StatusText.Text = $"Copied annotated image ({bmp.PixelWidth} × {bmp.PixelHeight} px) to clipboard";
    }

    private void SaveBtn_Click(object sender, RoutedEventArgs e)
    {
        var bmp = RenderAnnotatedBitmap();
        Directory.CreateDirectory(_saveDirectory);
        string safeRatio = _ratioLabel.Replace(':', 'x');
        string path = System.IO.Path.Combine(_saveDirectory, $"AspectSnap_{safeRatio}_{DateTime.Now:yyyyMMdd_HHmmss}_annotated.png");

        ScreenCaptureService.SaveBitmapSourceAsPng(bmp, path);
        System.Windows.Clipboard.SetImage(bmp);
        _onExported?.Invoke(bmp, path);
        StatusText.Text = $"Saved {System.IO.Path.GetFileName(path)} & copied to clipboard";
    }

    private void SaveAsBtn_Click(object sender, RoutedEventArgs e) => SaveAs();

    private void SaveAs()
    {
        var bmp = RenderAnnotatedBitmap();
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "PNG Image (*.png)|*.png",
            DefaultExt = ".png",
            FileName = $"AspectSnap_{_ratioLabel.Replace(':', 'x')}_{DateTime.Now:yyyyMMdd_HHmmss}_annotated.png",
            InitialDirectory = Directory.Exists(_saveDirectory)
                ? _saveDirectory
                : Environment.GetFolderPath(Environment.SpecialFolder.MyPictures)
        };

        if (dlg.ShowDialog(this) == true)
        {
            try
            {
                ScreenCaptureService.SaveBitmapSourceAsPng(bmp, dlg.FileName);
                _onExported?.Invoke(bmp, dlg.FileName);
                StatusText.Text = $"Saved to {dlg.FileName}";
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"Could not save file:\n{ex.Message}", "AspectSnap Editor",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private void ZoomOut_Click(object sender, RoutedEventArgs e) => SetZoom(_zoom / 1.2);
    private void ZoomIn_Click(object sender, RoutedEventArgs e) => SetZoom(_zoom * 1.2);
    private void Zoom100_Click(object sender, RoutedEventArgs e) => SetZoom(1.0);
    private void ZoomFit_Click(object sender, RoutedEventArgs e) => FitToWindow();

    private void FitToWindow()
    {
        double availW = Math.Max(200, CanvasScrollViewer.ViewportWidth - 48);
        double availH = Math.Max(200, CanvasScrollViewer.ViewportHeight - 48);
        if (availW <= 200 || availH <= 200)
        {
            availW = Math.Max(400, ActualWidth - 80);
            availH = Math.Max(300, ActualHeight - 190);
        }

        double scale = Math.Min(availW / _baseBitmap.PixelWidth, availH / _baseBitmap.PixelHeight);
        SetZoom(Math.Min(1.0, Math.Max(0.2, scale)));
    }

    private void SetZoom(double newZoom)
    {
        _zoom = Math.Clamp(newZoom, 0.2, 4.0);
        CanvasScaleTransform.ScaleX = _zoom;
        CanvasScaleTransform.ScaleY = _zoom;
        ZoomLabel.Text = $"{Math.Round(_zoom * 100)}%";
    }

    private void AnnotationWindow_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.FocusedElement is System.Windows.Controls.TextBox) return;

        bool ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        bool shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);

        if (ctrl)
        {
            switch (e.Key)
            {
                case Key.Z when shift:
                    Redo();
                    e.Handled = true;
                    return;
                case Key.Z:
                    Undo();
                    e.Handled = true;
                    return;
                case Key.Y:
                    Redo();
                    e.Handled = true;
                    return;
                case Key.C:
                    CopyToClipboard();
                    e.Handled = true;
                    return;
                case Key.S:
                    SaveAs();
                    e.Handled = true;
                    return;
            }
        }

        switch (e.Key)
        {
            case Key.Delete:
            case Key.Back:
                DeleteSelected();
                e.Handled = true;
                break;
            case Key.Escape:
                ClearSelection();
                SelectTool(AnnotationTool.Select);
                e.Handled = true;
                break;
            case Key.V: SelectTool(AnnotationTool.Select); e.Handled = true; break;
            case Key.P: SelectTool(AnnotationTool.Pen); e.Handled = true; break;
            case Key.H: SelectTool(AnnotationTool.Highlighter); e.Handled = true; break;
            case Key.L: SelectTool(AnnotationTool.Line); e.Handled = true; break;
            case Key.A: SelectTool(AnnotationTool.Arrow); e.Handled = true; break;
            case Key.D: SelectTool(AnnotationTool.DoubleArrow); e.Handled = true; break;
            case Key.R: SelectTool(AnnotationTool.Rectangle); e.Handled = true; break;
            case Key.O: SelectTool(AnnotationTool.Ellipse); e.Handled = true; break;
            case Key.T: SelectTool(AnnotationTool.Text); e.Handled = true; break;
            case Key.N: SelectTool(AnnotationTool.Step); e.Handled = true; break;
            case Key.B: SelectTool(AnnotationTool.Pixelate); e.Handled = true; break;
        }
    }

    private Point ClampToCanvas(Point p) =>
        new(Math.Clamp(p.X, 0, _baseBitmap.PixelWidth), Math.Clamp(p.Y, 0, _baseBitmap.PixelHeight));

    private static Rect ComputeDragRect(Point start, Point end, bool lockSquare)
    {
        double dx = end.X - start.X;
        double dy = end.Y - start.Y;

        if (lockSquare)
        {
            double side = Math.Max(Math.Abs(dx), Math.Abs(dy));
            dx = dx >= 0 ? side : -side;
            dy = dy >= 0 ? side : -side;
        }

        double x = dx >= 0 ? start.X : start.X + dx;
        double y = dy >= 0 ? start.Y : start.Y + dy;
        return new Rect(x, y, Math.Abs(dx), Math.Abs(dy));
    }

    private static Point SnapAngle(Point start, Point end)
    {
        double dx = end.X - start.X;
        double dy = end.Y - start.Y;
        double length = Math.Sqrt(dx * dx + dy * dy);
        if (length < 1) return end;

        double angle = Math.Atan2(dy, dx);
        double snapped = Math.Round(angle / (Math.PI / 4.0)) * (Math.PI / 4.0);
        return new Point(start.X + Math.Cos(snapped) * length, start.Y + Math.Sin(snapped) * length);
    }

    private SolidColorBrush CreateActiveBrush(double opacity = 1.0)
    {
        byte alpha = (byte)Math.Clamp(Math.Round(opacity * 255), 0, 255);
        var brush = new SolidColorBrush(Color.FromArgb(alpha, _activeColor.R, _activeColor.G, _activeColor.B));
        brush.Freeze();
        return brush;
    }

    private double GetTextFontSize() => _strokeThickness switch
    {
        <= 2.5 => 15,
        <= 5.0 => 20,
        <= 8.0 => 26,
        _ => 34
    };
}
