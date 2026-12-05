using System.Windows;

namespace AspectSnap.Models;

public enum AnnotationTool
{
    Select,
    Pen,
    Highlighter,
    Line,
    Arrow,
    DoubleArrow,
    Rectangle,
    Ellipse,
    Text,
    Step,
    Pixelate
}

public sealed class AnnotationMetadata
{
    public AnnotationTool Tool { get; init; }
    public int StepNumber { get; init; }
    public double Width { get; set; }
    public double Height { get; set; }
}

public interface IAnnotationAction
{
    void Undo();
    void Redo();
}

public sealed class AddElementAction(System.Windows.Controls.Canvas canvas, UIElement element) : IAnnotationAction
{
    public void Undo() => canvas.Children.Remove(element);

    public void Redo()
    {
        if (!canvas.Children.Contains(element))
        {
            canvas.Children.Add(element);
        }
    }
}

public sealed class RemoveElementAction(System.Windows.Controls.Canvas canvas, UIElement element, int index) : IAnnotationAction
{
    public void Undo()
    {
        if (!canvas.Children.Contains(element))
        {
            int insertAt = Math.Clamp(index, 0, canvas.Children.Count);
            canvas.Children.Insert(insertAt, element);
        }
    }

    public void Redo() => canvas.Children.Remove(element);
}

public sealed class MoveElementAction(
    UIElement element,
    double oldLeft,
    double oldTop,
    double newLeft,
    double newTop,
    Action? afterMove = null) : IAnnotationAction
{
    public void Undo()
    {
        System.Windows.Controls.Canvas.SetLeft(element, oldLeft);
        System.Windows.Controls.Canvas.SetTop(element, oldTop);
        afterMove?.Invoke();
    }

    public void Redo()
    {
        System.Windows.Controls.Canvas.SetLeft(element, newLeft);
        System.Windows.Controls.Canvas.SetTop(element, newTop);
        afterMove?.Invoke();
    }
}

public sealed class ClearElementsAction(System.Windows.Controls.Canvas canvas, List<UIElement> snapshot) : IAnnotationAction
{
    public void Undo()
    {
        canvas.Children.Clear();
        foreach (var item in snapshot)
        {
            canvas.Children.Add(item);
        }
    }

    public void Redo() => canvas.Children.Clear();
}
