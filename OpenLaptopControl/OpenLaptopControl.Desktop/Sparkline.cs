using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace OpenLaptopControl.Desktop;

public sealed class Sparkline : Control
{
    public static readonly StyledProperty<IReadOnlyList<double>?> ValuesProperty =
        AvaloniaProperty.Register<Sparkline, IReadOnlyList<double>?>(nameof(Values));
    public static readonly StyledProperty<IBrush?> StrokeProperty =
        AvaloniaProperty.Register<Sparkline, IBrush?>(nameof(Stroke));

    static Sparkline() => AffectsRender<Sparkline>(ValuesProperty, StrokeProperty);

    public IReadOnlyList<double>? Values
    {
        get => GetValue(ValuesProperty);
        set => SetValue(ValuesProperty, value);
    }

    public IBrush? Stroke
    {
        get => GetValue(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        var values = Values;
        if (values is not { Count: > 1 } || Stroke is null) return;
        var low = values.Min();
        var range = values.Max() - low;
        var pen = new Pen(Stroke, 1.6);
        Point At(int index) => new(2 + (Bounds.Width - 4) * index / (values.Count - 1),
            range == 0 ? Bounds.Height / 2 : 3 + (Bounds.Height - 6) * (1 - (values[index] - low) / range));
        for (int i = 1; i < values.Count; i++) context.DrawLine(pen, At(i - 1), At(i));
        context.DrawEllipse(Stroke, null, At(values.Count - 1), 2, 2);
    }
}
