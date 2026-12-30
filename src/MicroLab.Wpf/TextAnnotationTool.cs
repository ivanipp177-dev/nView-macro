using System.Globalization;
using System.Windows;
using System.Windows.Media;
using MicroLab.Measurement;
using DomainTextAnnotation = MicroLab.Measurement.TextAnnotation;

namespace MicroLab.Wpf;

/// <summary>Отрисовка и hit-test текстовой аннотации-комментария на снимке.</summary>
public sealed class TextAnnotationTool : IMeasurementTool
{
    private const double FontSize = 13;
    private const string FontFamily = "Segoe UI";

    public Type MeasurementType => typeof(DomainTextAnnotation);

    public void Draw(DrawingContext drawingContext, IMeasurementFigure measurement,
        MeasurementToolContext context, bool selected)
    {
        if (measurement is not DomainTextAnnotation annotation)
            throw new ArgumentException("TextAnnotationTool принимает только текстовую аннотацию.", nameof(measurement));
        if (string.IsNullOrEmpty(annotation.Text)) return;

        Point anchor = context.ImageToView(new Point(
            annotation.X * context.ImageWidth, annotation.Y * context.ImageHeight));
        context.DrawLabel(drawingContext, annotation.Text, anchor);
        if (selected)
        {
            Rect rect = GetScreenRect(annotation, context);
            var outline = new Pen(new SolidColorBrush(Color.FromRgb(255, 145, 0)), 1.6);
            drawingContext.DrawRoundedRectangle(null, outline, rect, 4, 4);
        }
    }

    public bool HitTest(IMeasurementFigure measurement, Point viewPoint, MeasurementToolContext context)
    {
        if (measurement is not DomainTextAnnotation annotation) return false;
        if (string.IsNullOrEmpty(annotation.Text)) return false;
        return GetScreenRect(annotation, context).Contains(viewPoint);
    }

    public int? HitTestHandle(IMeasurementFigure measurement, Point viewPoint, MeasurementToolContext context) => null;

    /// <summary>Прямоугольник надписи на экране; повторяет выравнивание подписи в ZoomImageView.</summary>
    public Rect GetScreenRect(DomainTextAnnotation annotation, MeasurementToolContext context)
    {
        var text = new FormattedText(annotation.Text ?? string.Empty, CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight, new Typeface(FontFamily), FontSize, Brushes.White, context.PixelsPerDip);
        Point anchor = context.ImageToView(new Point(
            annotation.X * context.ImageWidth, annotation.Y * context.ImageHeight));
        double x = Math.Clamp(anchor.X, 2, Math.Max(2, context.ViewSize.Width - text.Width - 14));
        double y = Math.Clamp(anchor.Y, 2, Math.Max(2, context.ViewSize.Height - text.Height - 8));
        return new Rect(x, y, text.Width + 12, text.Height + 6);
    }
}
