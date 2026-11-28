using System.Windows;
using System.Windows.Media;

namespace TemizPC.App.Controls;

public sealed class SelectionGauge : FrameworkElement
{
    public static readonly DependencyProperty FractionProperty = DependencyProperty.Register(
        nameof(Fraction), typeof(double), typeof(SelectionGauge),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly Brush DialFill = FrozenBrush(Color.FromRgb(39, 81, 82));
    private static readonly Pen TrackPen = FrozenPen(Color.FromRgb(63, 109, 109), 7);
    private static readonly Pen ArcPen = FrozenPen(Color.FromRgb(150, 234, 208), 7);
    private static readonly Pen TickPen = FrozenPen(Color.FromArgb(125, 184, 224, 218), 1);

    public double Fraction
    {
        get => (double)GetValue(FractionProperty);
        set => SetValue(FractionProperty, value);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        var center = new Point(ActualWidth / 2, ActualHeight / 2);
        var radius = Math.Max(0, Math.Min(ActualWidth, ActualHeight) / 2 - 13);
        if (radius == 0)
        {
            return;
        }

        drawingContext.DrawEllipse(DialFill, TrackPen, center, radius, radius);
        for (var tick = 0; tick < 48; tick++)
        {
            var angle = tick * Math.Tau / 48;
            drawingContext.DrawLine(TickPen, PointOnCircle(center, radius + 8, angle), PointOnCircle(center, radius + 12, angle));
        }

        var fraction = Math.Clamp(Fraction, 0, 1);
        if (fraction <= 0)
        {
            return;
        }

        if (fraction >= 1)
        {
            drawingContext.DrawEllipse(null, ArcPen, center, radius, radius);
            return;
        }

        var arc = new StreamGeometry();
        using (var geometry = arc.Open())
        {
            geometry.BeginFigure(PointOnCircle(center, radius, 0), isFilled: false, isClosed: false);
            geometry.ArcTo(PointOnCircle(center, radius, fraction * Math.Tau), new Size(radius, radius), 0,
                fraction > .5, SweepDirection.Clockwise, isStroked: true, isSmoothJoin: true);
        }
        arc.Freeze();
        drawingContext.DrawGeometry(null, ArcPen, arc);
    }

    private static Point PointOnCircle(Point center, double radius, double angle) =>
        new(center.X + radius * Math.Sin(angle), center.Y - radius * Math.Cos(angle));

    private static Brush FrozenBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static Pen FrozenPen(Color color, double width)
    {
        var pen = new Pen(FrozenBrush(color), width);
        pen.Freeze();
        return pen;
    }
}
