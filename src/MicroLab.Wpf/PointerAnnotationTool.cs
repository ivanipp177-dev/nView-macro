using System.Windows;
using System.Windows.Media;
using MicroLab.Measurement;
using DomainPointerAnnotation = MicroLab.Measurement.PointerAnnotation;

namespace MicroLab.Wpf;

/// <summary>Отрисовка и hit-test комментария-указателя (стрелки от хвоста к острию).</summary>
public sealed class PointerAnnotationTool : IMeasurementTool
{
    public const int TipHandle = 0;
    public const int TailHandle = 1;
    public const int MoveHandle = 2;

    private const double HitTolerance = 8;
    private const double HandleHitRadius = 11;
    private const double ArrowHeadLength = 12;
    private const double ArrowHeadAngleRadians = 0.42;

    private Point _constructionTipImage;
    private Point _constructionTailImage;

    public bool IsConstructing { get; private set; }
    public Point ConstructionTipImage => _constructionTipImage;
    public Point ConstructionTailImage => _constructionTailImage;

    public Type MeasurementType => typeof(DomainPointerAnnotation);

    public void BeginConstruction(Point tipImage)
    {
        _constructionTipImage = _constructionTailImage = tipImage;
        IsConstructing = true;
    }

    public void UpdateConstruction(Point tailImage) => _constructionTailImage = tailImage;

    public void ClearConstruction()
    {
        IsConstructing = false;
        _constructionTipImage = _constructionTailImage = default;
    }

    /// <summary>Создаёт модель указателя в нормализованных координатах изображения.</summary>
    public DomainPointerAnnotation? CreateMeasurement(Guid id, Point tipImage, Point tailImage,
        double imageWidth, double imageHeight, string text)
    {
        if (imageWidth <= 0 || imageHeight <= 0) return null;
        return new DomainPointerAnnotation(id,
            tipImage.X / imageWidth, tipImage.Y / imageHeight,
            tailImage.X / imageWidth, tailImage.Y / imageHeight,
            text ?? string.Empty);
    }

    public void DrawPending(DrawingContext drawingContext, MeasurementToolContext context)
    {
        if (!IsConstructing) return;
        Point tip = context.ImageToView(_constructionTipImage);
        Point tail = context.ImageToView(_constructionTailImage);
        DrawArrow(drawingContext, tail, tip, context.LineColor);
    }

    public void Draw(DrawingContext drawingContext, IMeasurementFigure measurement,
        MeasurementToolContext context, bool selected)
    {
        if (measurement is not DomainPointerAnnotation pointer)
            throw new ArgumentException("PointerAnnotationTool принимает только указатель.", nameof(measurement));

        Point tip = context.ImageToView(new Point(pointer.TipX * context.ImageWidth, pointer.TipY * context.ImageHeight));
        Point tail = context.ImageToView(new Point(pointer.TailX * context.ImageWidth, pointer.TailY * context.ImageHeight));
        Color color = selected ? Color.FromRgb(64, 196, 255) : context.LineColor;
        DrawArrow(drawingContext, tail, tip, color);
        if (!string.IsNullOrWhiteSpace(pointer.Text))
            context.DrawLabel(drawingContext, pointer.Text, new Point(tail.X + 9, tail.Y - 12));
        if (selected) DrawHandles(drawingContext, tip, tail);
    }

    public bool HitTest(IMeasurementFigure measurement, Point viewPoint, MeasurementToolContext context)
    {
        if (measurement is not DomainPointerAnnotation pointer) return false;
        GetScreenPoints(pointer, context, out Point tip, out Point tail);
        Vector segment = tip - tail;
        double lengthSquared = segment.LengthSquared;
        double t = lengthSquared <= 0 ? 0 : Math.Clamp(Vector.Multiply(viewPoint - tail, segment) / lengthSquared, 0, 1);
        Point closest = tail + t * segment;
        return (viewPoint - closest).Length <= HitTolerance
            || (viewPoint - tip).Length <= HandleHitRadius
            || (viewPoint - tail).Length <= HandleHitRadius;
    }

    public int? HitTestHandle(IMeasurementFigure measurement, Point viewPoint, MeasurementToolContext context)
    {
        if (measurement is not DomainPointerAnnotation pointer) return null;
        GetScreenPoints(pointer, context, out Point tip, out Point tail);
        Point center = new((tip.X + tail.X) / 2, (tip.Y + tail.Y) / 2);
        if ((viewPoint - center).Length <= HandleHitRadius) return MoveHandle;
        if ((viewPoint - tip).Length <= HandleHitRadius) return TipHandle;
        if ((viewPoint - tail).Length <= HandleHitRadius) return TailHandle;
        return null;
    }

    private static void GetScreenPoints(DomainPointerAnnotation pointer, MeasurementToolContext context,
        out Point tip, out Point tail)
    {
        tip = context.ImageToView(new Point(pointer.TipX * context.ImageWidth, pointer.TipY * context.ImageHeight));
        tail = context.ImageToView(new Point(pointer.TailX * context.ImageWidth, pointer.TailY * context.ImageHeight));
    }

    private static void DrawArrow(DrawingContext drawingContext, Point tail, Point tip, Color color)
    {
        var pen = new Pen(new SolidColorBrush(color), 2.2);
        drawingContext.DrawLine(pen, tail, tip);

        Vector direction = tip - tail;
        if (direction.Length > 0.5)
        {
            direction.Normalize();
            var headPen = new Pen(new SolidColorBrush(color), 2.2);
            Point barb1 = tip - Rotate(direction, ArrowHeadAngleRadians) * ArrowHeadLength;
            Point barb2 = tip - Rotate(direction, -ArrowHeadAngleRadians) * ArrowHeadLength;
            drawingContext.DrawLine(headPen, barb1, tip);
            drawingContext.DrawLine(headPen, barb2, tip);
        }

        var outline = new Pen(new SolidColorBrush(Color.FromArgb(220, 20, 24, 28)), 1.2);
        drawingContext.DrawEllipse(new SolidColorBrush(color), outline, tip, 3.5, 3.5);
    }

    private static Vector Rotate(Vector vector, double angleRadians)
    {
        double cos = Math.Cos(angleRadians);
        double sin = Math.Sin(angleRadians);
        return new Vector(vector.X * cos - vector.Y * sin, vector.X * sin + vector.Y * cos);
    }

    private static void DrawHandles(DrawingContext context, Point tip, Point tail)
    {
        Point center = new((tip.X + tail.X) / 2, (tip.Y + tail.Y) / 2);
        var outline = new Pen(new SolidColorBrush(Color.FromRgb(25, 30, 35)), 1.5);
        context.DrawEllipse(Brushes.White, outline, tip, 6.5, 6.5);
        context.DrawEllipse(Brushes.White, outline, tail, 6.5, 6.5);
        context.DrawEllipse(new SolidColorBrush(Color.FromRgb(255, 145, 0)), outline, center, 5.5, 5.5);
    }
}
