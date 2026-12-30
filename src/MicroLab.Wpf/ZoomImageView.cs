using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

using MicroLab.Measurement;
using DomainLineMeasurement = MicroLab.Measurement.LineMeasurement;
using DomainCircleMeasurement = MicroLab.Measurement.CircleMeasurement;
using DomainEllipseMeasurement = MicroLab.Measurement.EllipseMeasurement;
using DomainFreeContourMeasurement = MicroLab.Measurement.FreeContourMeasurement;
using DomainRectangleMeasurement = MicroLab.Measurement.RectangleMeasurement;
using DomainPolylineMeasurement = MicroLab.Measurement.PolylineMeasurement;
using DomainPointerAnnotation = MicroLab.Measurement.PointerAnnotation;
using DomainTextAnnotation = MicroLab.Measurement.TextAnnotation;
namespace MicroLab.Wpf;

/// <summary>Показывает изображение по размеру области просмотра; колесо меняет масштаб вокруг курсора.</summary>
public sealed class ZoomImageView : Border
{
    public static readonly DependencyProperty SourceProperty = DependencyProperty.Register(
        nameof(Source), typeof(ImageSource), typeof(ZoomImageView),
        new PropertyMetadata(null, (d, e) => ((ZoomImageView)d).SetSource((ImageSource?)e.NewValue)));
    public static readonly DependencyProperty ZoomFactorProperty = DependencyProperty.Register(
        nameof(ZoomFactor), typeof(double), typeof(ZoomImageView),
        new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));
    public static readonly DependencyProperty ViewportRectProperty = DependencyProperty.Register(
        nameof(ViewportRect), typeof(Rect), typeof(ZoomImageView),
        new FrameworkPropertyMetadata(new Rect(0, 0, 1, 1)));
    public static readonly DependencyProperty CalibrationMarksProperty = DependencyProperty.Register(
        nameof(CalibrationMarks), typeof(ObservableCollection<MicroLab.Core.CalibrationMark>), typeof(ZoomImageView),
        new PropertyMetadata(null, (d, e) => ((ZoomImageView)d).SetCalibrationMarks(
            (ObservableCollection<MicroLab.Core.CalibrationMark>?)e.OldValue,
            (ObservableCollection<MicroLab.Core.CalibrationMark>?)e.NewValue)));
    public static readonly DependencyProperty MeasurementsProperty = DependencyProperty.Register(
        nameof(Measurements), typeof(ObservableCollection<IMeasurementFigure>), typeof(ZoomImageView),
        new PropertyMetadata(null, (d, e) => ((ZoomImageView)d).SetMeasurements(
            (ObservableCollection<IMeasurementFigure>?)e.OldValue,
            (ObservableCollection<IMeasurementFigure>?)e.NewValue)));
    public static readonly DependencyProperty ActiveMeasurementToolProperty = DependencyProperty.Register(
        nameof(ActiveMeasurementTool), typeof(MeasurementToolKind), typeof(ZoomImageView),
        new PropertyMetadata(MeasurementToolKind.None, (d, e) => ((ZoomImageView)d).UpdateMeasurementCursor()));
    public static readonly RoutedEvent MeasurementModeDeactivateRequestedEvent = EventManager.RegisterRoutedEvent(
        nameof(MeasurementModeDeactivateRequested), RoutingStrategy.Bubble, typeof(RoutedEventHandler), typeof(ZoomImageView));

    /// <summary>Запрос отключения активного режима измерения (ПКМ на изображении).</summary>
    public event RoutedEventHandler MeasurementModeDeactivateRequested
    {
        add => AddHandler(MeasurementModeDeactivateRequestedEvent, value);
        remove => RemoveHandler(MeasurementModeDeactivateRequestedEvent, value);
    }
    public static readonly DependencyProperty SelectedMeasurementIdProperty = DependencyProperty.Register(
        nameof(SelectedMeasurementId), typeof(Guid?), typeof(ZoomImageView),
        new PropertyMetadata(null, (d, e) => ((ZoomImageView)d).InvalidateVisual()));
    public static readonly DependencyProperty MicrometersPerPixelProperty = DependencyProperty.Register(
        nameof(MicrometersPerPixel), typeof(double), typeof(ZoomImageView),
        new PropertyMetadata(0d, (d, e) => ((ZoomImageView)d).InvalidateVisual()));
    public static readonly DependencyProperty ScaleBarVisibleProperty = DependencyProperty.Register(
        nameof(ScaleBarVisible), typeof(bool), typeof(ZoomImageView),
        new PropertyMetadata(false, (d, e) => ((ZoomImageView)d).OnScaleBarVisibilityChanged((bool)e.NewValue)));
    public static readonly DependencyProperty ScaleBarSelectedProperty = DependencyProperty.Register(
        nameof(ScaleBarSelected), typeof(bool), typeof(ZoomImageView),
        new PropertyMetadata(false, (d, e) => ((ZoomImageView)d).InvalidateVisual()));
    public static readonly DependencyProperty ScaleBarPositionProperty = DependencyProperty.Register(
        nameof(ScaleBarPosition), typeof(Point?), typeof(ZoomImageView),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
            (d, e) => ((ZoomImageView)d).InvalidateVisual()));
    public static readonly DependencyProperty SignificantDigitsProperty = DependencyProperty.Register(
        nameof(SignificantDigits), typeof(int), typeof(ZoomImageView),
        new PropertyMetadata(2, (d, e) => ((ZoomImageView)d).InvalidateVisual()));
    public static readonly DependencyProperty ShowPixelLengthProperty = DependencyProperty.Register(
        nameof(ShowPixelLength), typeof(bool), typeof(ZoomImageView),
        new PropertyMetadata(true, (d, e) => ((ZoomImageView)d).InvalidateVisual()));
    public static readonly DependencyProperty MeasurementLineColorProperty = DependencyProperty.Register(
        nameof(MeasurementLineColor), typeof(Color), typeof(ZoomImageView),
        new PropertyMetadata(Color.FromRgb(255, 255, 0), (d, e) => ((ZoomImageView)d).InvalidateVisual()));
    public static readonly DependencyProperty ScaleBarLengthMicrometersProperty = DependencyProperty.Register(
        nameof(ScaleBarLengthMicrometers), typeof(double), typeof(ZoomImageView),
        new PropertyMetadata(10d, (d, e) => ((ZoomImageView)d).InvalidateVisual()));


    private const double ZoomStep = 1.2;
    private const double MaxZoomFactor = 64;
    private ObservableCollection<MicroLab.Core.CalibrationMark>? _calibrationMarks;
    private readonly Grid _overlay = new() { Background = Brushes.Transparent };
    private readonly LineMeasurementTool _lineMeasurementTool = new();
    private readonly CircleMeasurementTool _circleMeasurementTool = new();
    private readonly EllipseMeasurementTool _ellipseMeasurementTool = new();
    private readonly RectangleMeasurementTool _rectangleMeasurementTool = new();
    private readonly PolylineMeasurementTool _polylineMeasurementTool = new();
    private readonly FreeContourMeasurementTool _freeContourMeasurementTool = new();
    private readonly PointerAnnotationTool _pointerAnnotationTool = new();
    private readonly TextAnnotationTool _textAnnotationTool = new();
    private readonly ScrollBar _horizontalScrollBar = new()
    {
        Orientation = Orientation.Horizontal,
        Height = 16,
        HorizontalAlignment = HorizontalAlignment.Stretch,
        VerticalAlignment = VerticalAlignment.Bottom,
        Margin = new Thickness(0, 0, 16, 0),
        Visibility = Visibility.Collapsed,
    };
    private readonly ScrollBar _verticalScrollBar = new()
    {
        Orientation = Orientation.Vertical,
        Width = 16,
        HorizontalAlignment = HorizontalAlignment.Right,
        VerticalAlignment = VerticalAlignment.Stretch,
        Margin = new Thickness(0, 0, 0, 16),
        Visibility = Visibility.Collapsed,
    };
    private readonly ZoomImageInputController _inputController;
    private bool _updatingScrollBars;
    private WriteableBitmap? _liveBitmap;
    private double _imageWidth;
    private double _imageHeight;
    private double _fitScale = 1;
    private double _zoomFactor = 1;
    private double _scale = 1;
    private double _offsetX;
    private double _offsetY;
    private Size _lastViewportSize;

    private bool _isPanning;
    private bool _isDraggingScaleBar;
    private Point _scaleBarDragAnchor;
    private Point _scaleBarOriginalStart;
    private Point _lastPanPoint;
    private IMeasurementFigure? _draggingAnnotation;
    private int _annotationDragHandle;
    private Point _annotationDragAnchorImage;
    private Point _annotationDragOriginalTipImage;
    private Point _annotationDragOriginalTailImage;
    private Point _annotationDragOriginalTextImage;
    private DateTime _lastAnnotationClickUtc = DateTime.MinValue;
    private Guid _lastAnnotationClickId;
    private Point _lastAnnotationClickPoint;

    public ZoomImageView()
    {
        ClipToBounds = true;
        Focusable = true;
        HorizontalAlignment = HorizontalAlignment.Stretch;
        VerticalAlignment = VerticalAlignment.Stretch;
        _overlay.Children.Add(_horizontalScrollBar);
        _overlay.Children.Add(_verticalScrollBar);
        Child = _overlay;
        _inputController = new ZoomImageInputController(this, _horizontalScrollBar, _verticalScrollBar,
            OnPreviewMouseWheel, OnPreviewMouseDown, OnPreviewMouseMove, OnPreviewMouseUp,
            OnLostMouseCapture, OnHorizontalScrollBarValueChanged, OnVerticalScrollBarValueChanged);
    }

    public ImageSource? Source
    {
        get => (ImageSource?)GetValue(SourceProperty);
        set => SetValue(SourceProperty, value);
    }

    /// <summary>Фактический масштаб в экранных пикселях на пиксель изображения (1 = 100%).</summary>
    public double ZoomFactor
    {
        get => (double)GetValue(ZoomFactorProperty);
        set => SetValue(ZoomFactorProperty, value);
    }

    /// <summary>Нормализованная область исходного изображения, видимая в элементе.</summary>
    public Rect ViewportRect
    {
        get => (Rect)GetValue(ViewportRectProperty);
        set => SetValue(ViewportRectProperty, value);
    }

    public ObservableCollection<MicroLab.Core.CalibrationMark>? CalibrationMarks
    {
        get => (ObservableCollection<MicroLab.Core.CalibrationMark>?)GetValue(CalibrationMarksProperty);
        set => SetValue(CalibrationMarksProperty, value);
    }

    private void SetCalibrationMarks(ObservableCollection<MicroLab.Core.CalibrationMark>? oldMarks,
        ObservableCollection<MicroLab.Core.CalibrationMark>? newMarks)
    {
        if (oldMarks is not null) oldMarks.CollectionChanged -= CalibrationMarks_CollectionChanged;
        _calibrationMarks = newMarks;
        if (newMarks is not null) newMarks.CollectionChanged += CalibrationMarks_CollectionChanged;
        InvalidateVisual();
    }

    private void CalibrationMarks_CollectionChanged(object? sender,
        System.Collections.Specialized.NotifyCollectionChangedEventArgs e) => InvalidateVisual();

    public ObservableCollection<IMeasurementFigure>? Measurements
    {
        get => (ObservableCollection<IMeasurementFigure>?)GetValue(MeasurementsProperty);
        set => SetValue(MeasurementsProperty, value);
    }

    public MeasurementToolKind ActiveMeasurementTool
    {
        get => (MeasurementToolKind)GetValue(ActiveMeasurementToolProperty);
        set => SetValue(ActiveMeasurementToolProperty, value);
    }

    public Guid? SelectedMeasurementId
    {
        get => (Guid?)GetValue(SelectedMeasurementIdProperty);
        set => SetValue(SelectedMeasurementIdProperty, value);
    }

    public double MicrometersPerPixel
    {
        get => (double)GetValue(MicrometersPerPixelProperty);
        set => SetValue(MicrometersPerPixelProperty, value);
    }

    private IEnumerable<T> OfType<T>() where T : class, IMeasurementFigure =>
        Measurements?.OfType<T>() ?? Enumerable.Empty<T>();

    private bool IsLineMeasurementMode => ActiveMeasurementTool == MeasurementToolKind.Line;
    private bool IsCircleMeasurementMode => ActiveMeasurementTool == MeasurementToolKind.Circle;
    private bool IsEllipseMeasurementMode => ActiveMeasurementTool == MeasurementToolKind.Ellipse;
    private bool IsFreeContourMeasurementMode => ActiveMeasurementTool == MeasurementToolKind.FreeContour;
    private bool IsRectangleMeasurementMode => ActiveMeasurementTool == MeasurementToolKind.Rectangle;
    private bool IsPolylineMeasurementMode => ActiveMeasurementTool == MeasurementToolKind.Polyline;
    private bool IsPointerAnnotationMode => ActiveMeasurementTool == MeasurementToolKind.Pointer;
    private bool IsTextAnnotationMode => ActiveMeasurementTool == MeasurementToolKind.Text;

    private Guid? SelectedLineId { get => GetSelectedId<DomainLineMeasurement>(); set => SetSelectedId<DomainLineMeasurement>(value); }
    private Guid? SelectedCircleId { get => GetSelectedId<DomainCircleMeasurement>(); set => SetSelectedId<DomainCircleMeasurement>(value); }
    private Guid? SelectedEllipseId { get => GetSelectedId<DomainEllipseMeasurement>(); set => SetSelectedId<DomainEllipseMeasurement>(value); }
    private Guid? SelectedFreeContourId { get => GetSelectedId<DomainFreeContourMeasurement>(); set => SetSelectedId<DomainFreeContourMeasurement>(value); }
    private Guid? SelectedRectangleId { get => GetSelectedId<DomainRectangleMeasurement>(); set => SetSelectedId<DomainRectangleMeasurement>(value); }
    private Guid? SelectedPolylineId { get => GetSelectedId<DomainPolylineMeasurement>(); set => SetSelectedId<DomainPolylineMeasurement>(value); }
    private Guid? SelectedPointerId { get => GetSelectedId<DomainPointerAnnotation>(); set => SetSelectedId<DomainPointerAnnotation>(value); }
    private Guid? SelectedTextId { get => GetSelectedId<DomainTextAnnotation>(); set => SetSelectedId<DomainTextAnnotation>(value); }

    private Guid? GetSelectedId<T>() where T : class, IMeasurementFigure =>
        SelectedMeasurementId is { } id && OfType<T>().Any(item => item.Id == id) ? id : null;

    private void SetSelectedId<T>(Guid? id) where T : class, IMeasurementFigure
    {
        if (id is { } selectedId)
        {
            if (OfType<T>().Any(item => item.Id == selectedId)) SelectedMeasurementId = selectedId;
        }
        else if (GetSelectedId<T>() is not null)
        {
            SelectedMeasurementId = null;
        }
    }

    public bool ScaleBarVisible
    {
        get => (bool)GetValue(ScaleBarVisibleProperty);
        set => SetValue(ScaleBarVisibleProperty, value);
    }

    public bool ScaleBarSelected
    {
        get => (bool)GetValue(ScaleBarSelectedProperty);
        set => SetValue(ScaleBarSelectedProperty, value);
    }

    public Point? ScaleBarPosition
    {
        get => (Point?)GetValue(ScaleBarPositionProperty);
        set => SetValue(ScaleBarPositionProperty, value);
    }

    public int SignificantDigits
    {
        get => (int)GetValue(SignificantDigitsProperty);
        set => SetValue(SignificantDigitsProperty, value);
    }

    public bool ShowPixelLength
    {
        get => (bool)GetValue(ShowPixelLengthProperty);
        set => SetValue(ShowPixelLengthProperty, value);
    }

    public Color MeasurementLineColor
    {
        get => (Color)GetValue(MeasurementLineColorProperty);
        set => SetValue(MeasurementLineColorProperty, value);
    }

    public double ScaleBarLengthMicrometers
    {
        get => (double)GetValue(ScaleBarLengthMicrometersProperty);
        set => SetValue(ScaleBarLengthMicrometersProperty, value);
    }

    private void DrawCalibrationMarks(DrawingContext drawingContext)
    {
        if (CalibrationMarks is not { Count: > 0 } marks) return;
        double radius = Math.Clamp(7 * VisualTreeHelper.GetDpi(this).DpiScaleX, 5, 11);
        var color = MeasurementLineColor;
        var pen = new Pen(new SolidColorBrush(color), 2.5);
        pen.Freeze();
        var fill = new SolidColorBrush(Color.FromArgb(80, color.R, color.G, color.B));
        fill.Freeze();
        var labelBackground = new SolidColorBrush(Color.FromArgb(210, 0, 0, 0));
        labelBackground.Freeze();
        for (int i = 0; i < marks.Count; i++)
        {
            MicroLab.Core.CalibrationMark mark = marks[i];
            Point point = ImageToView(new Point(mark.X, mark.Y));
            if (!new Rect(RenderSize).Contains(point)) continue;
            drawingContext.DrawEllipse(fill, pen, point, radius, radius);
            double fontSize = Math.Max(11, radius * 1.8);
            var text = new FormattedText((i + 1).ToString(CultureInfo.InvariantCulture),
                CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                new Typeface("Segoe UI"), fontSize, Brushes.White,
                VisualTreeHelper.GetDpi(this).PixelsPerDip);
            var labelRect = new Rect(point.X + radius + 2, point.Y - text.Height / 2,
                text.Width + 6, text.Height + 2);
            drawingContext.DrawRoundedRectangle(labelBackground, null, labelRect, 3, 3);
            drawingContext.DrawText(text, new Point(labelRect.X + 3, labelRect.Y + 1));
        }
    }

    private MeasurementToolContext CreateMeasurementToolContext() => new(
        _imageWidth,
        _imageHeight,
        _scale,
        ImageToView,
        MeasurementLineColor,
        RenderSize,
        VisualTreeHelper.GetDpi(this).PixelsPerDip,
        FormatSignificantDigits,
        DrawMeasurementLabel,
        ShowPixelLength);

    private void ReplaceMeasurement(IMeasurementFigure updated)
    {
        if (Measurements is null) return;
        for (int i = 0; i < Measurements.Count; i++)
        {
            if (Measurements[i].GetType() != updated.GetType() || Measurements[i].Id != updated.Id) continue;
            Measurements[i] = updated;
            return;
        }
    }

    private void SetMeasurements(ObservableCollection<IMeasurementFigure>? oldValue,
        ObservableCollection<IMeasurementFigure>? newValue)
    {
        if (oldValue is not null) oldValue.CollectionChanged -= OnMeasurementsChanged;
        if (newValue is not null) newValue.CollectionChanged += OnMeasurementsChanged;
        InvalidateVisual();
    }

    private void OnMeasurementsChanged(object? sender, NotifyCollectionChangedEventArgs e) => InvalidateVisual();

    private void OnScaleBarVisibilityChanged(bool visible)
    {
        if (!visible) ScaleBarSelected = false;
        InvalidateVisual();
    }

    private void UpdateMeasurementCursor()
    {
        if (!IsLineMeasurementMode && _lineMeasurementTool.IsConstructing)
        {
            _lineMeasurementTool.ClearConstruction();
            if (IsMouseCaptured) ReleaseMouseCapture();
        }
        if (!IsCircleMeasurementMode)
        {
            _circleMeasurementTool.ClearConstruction();
        }
        if (!IsEllipseMeasurementMode)
        {
            _ellipseMeasurementTool.ClearConstruction();
        }
        if (!IsFreeContourMeasurementMode)
        {
            _freeContourMeasurementTool.ClearConstruction();
        }
        if (!IsRectangleMeasurementMode)
        {
            _rectangleMeasurementTool.ClearConstruction();
        }
        if (!IsPolylineMeasurementMode)
        {
            _polylineMeasurementTool.ClearConstruction();
        }
        if (!IsPointerAnnotationMode && _pointerAnnotationTool.IsConstructing)
        {
            _pointerAnnotationTool.ClearConstruction();
            if (IsMouseCaptured) ReleaseMouseCapture();
        }
        if (!_lineMeasurementTool.IsConstructing && !_lineMeasurementTool.IsDraggingHandle && !_circleMeasurementTool.IsDraggingHandle && !_ellipseMeasurementTool.IsDraggingHandle &&
            !_freeContourMeasurementTool.IsDraggingNode && !_rectangleMeasurementTool.IsDraggingHandle && !_polylineMeasurementTool.IsDraggingNode && !_isDraggingScaleBar && !_pointerAnnotationTool.IsConstructing && _draggingAnnotation is null)
            Cursor = IsLineMeasurementMode || IsCircleMeasurementMode || IsEllipseMeasurementMode ||
                IsFreeContourMeasurementMode || IsRectangleMeasurementMode || IsPolylineMeasurementMode || IsPointerAnnotationMode || IsTextAnnotationMode ? Cursors.Cross : null;
        InvalidateVisual();
    }

    private void PublishZoomFactor()
    {
        double screenPixelScale = _scale * VisualTreeHelper.GetDpi(this).DpiScaleX;
        if (!double.IsFinite(screenPixelScale) || Math.Abs(ZoomFactor - screenPixelScale) < 0.0001) return;
        SetCurrentValue(ZoomFactorProperty, screenPixelScale);
        BindingOperations.GetBindingExpression(this, ZoomFactorProperty)?.UpdateSource();
    }

    private void PublishViewportRect()
    {
        Rect viewport = new(0, 0, 1, 1);
        double scaledWidth = _imageWidth * _scale;
        double scaledHeight = _imageHeight * _scale;
        if (_imageWidth > 0 && _imageHeight > 0 && scaledWidth > 0 && scaledHeight > 0
            && RenderSize.Width > 0 && RenderSize.Height > 0)
        {
            double left = Math.Clamp(-_offsetX / scaledWidth, 0, 1);
            double top = Math.Clamp(-_offsetY / scaledHeight, 0, 1);
            double right = Math.Clamp((RenderSize.Width - _offsetX) / scaledWidth, 0, 1);
            double bottom = Math.Clamp((RenderSize.Height - _offsetY) / scaledHeight, 0, 1);
            viewport = new Rect(left, top, Math.Max(0, right - left), Math.Max(0, bottom - top));
        }

        if (ViewportRect == viewport) return;
        SetCurrentValue(ViewportRectProperty, viewport);
        BindingOperations.GetBindingExpression(this, ViewportRectProperty)?.UpdateSource();
    }

    // Size the viewer from the available viewport, not from the image's natural resolution.
    protected override Size MeasureOverride(Size availableSize)
    {
        Size desired = base.MeasureOverride(availableSize);
        double width = double.IsInfinity(availableSize.Width) ? Math.Max(_imageWidth, desired.Width) : availableSize.Width;
        double height = double.IsInfinity(availableSize.Height) ? Math.Max(_imageHeight, desired.Height) : availableSize.Height;
        return new Size(Math.Max(0, width), Math.Max(0, height));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        Size arranged = base.ArrangeOverride(finalSize);
        bool viewportChanged = Math.Abs(finalSize.Width - _lastViewportSize.Width) > 0.5
            || Math.Abs(finalSize.Height - _lastViewportSize.Height) > 0.5;
        _lastViewportSize = finalSize;
        if (viewportChanged) FitToViewport(finalSize, resetZoom: false);
        else UpdateScrollBars(finalSize);
        return arranged;
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);
        if (Source is null || _imageWidth <= 0 || _imageHeight <= 0 || _scale <= 0) return;

        drawingContext.PushClip(new RectangleGeometry(new Rect(RenderSize)));
        drawingContext.DrawImage(Source,
            new Rect(_offsetX, _offsetY, _imageWidth * _scale, _imageHeight * _scale));
        DrawCalibrationMarks(drawingContext);
        MeasurementToolContext toolContext = CreateMeasurementToolContext();
        foreach (var line in OfType<DomainLineMeasurement>())
            _lineMeasurementTool.Draw(drawingContext, line, toolContext, line.Id == SelectedMeasurementId);
        foreach (var circle in OfType<DomainCircleMeasurement>())
            _circleMeasurementTool.Draw(drawingContext, circle, toolContext, circle.Id == SelectedMeasurementId);
        foreach (var ellipse in OfType<DomainEllipseMeasurement>())
            _ellipseMeasurementTool.Draw(drawingContext, ellipse, toolContext, ellipse.Id == SelectedMeasurementId);
        foreach (var contour in OfType<DomainFreeContourMeasurement>())
            _freeContourMeasurementTool.Draw(drawingContext, contour, toolContext,
                contour.Id == SelectedMeasurementId);
        _freeContourMeasurementTool.DrawPending(drawingContext, toolContext);
        string? freeContourError = _freeContourMeasurementTool.ConstructionError;
        if (!string.IsNullOrEmpty(freeContourError))
            DrawMeasurementLabel(drawingContext, freeContourError, new Point(10, 50));
        foreach (var rectangle in OfType<DomainRectangleMeasurement>())
            _rectangleMeasurementTool.Draw(drawingContext, rectangle, toolContext,
                rectangle.Id == SelectedMeasurementId);
        _rectangleMeasurementTool.DrawPending(drawingContext, toolContext);
        string? rectangleError = _rectangleMeasurementTool.ConstructionError;
        if (!string.IsNullOrEmpty(rectangleError))
            DrawMeasurementLabel(drawingContext, rectangleError, new Point(10, 90));
        foreach (var polyline in OfType<DomainPolylineMeasurement>())
            _polylineMeasurementTool.Draw(drawingContext, polyline, toolContext,
                polyline.Id == SelectedMeasurementId);
        _polylineMeasurementTool.DrawPending(drawingContext, toolContext);
        string? polylineError = _polylineMeasurementTool.ConstructionError;
        if (!string.IsNullOrEmpty(polylineError))
            DrawMeasurementLabel(drawingContext, polylineError, new Point(10, 110));
        _circleMeasurementTool.DrawPending(drawingContext, toolContext);
        string? circleError = _circleMeasurementTool.ConstructionError;
        if (!string.IsNullOrEmpty(circleError))
            DrawMeasurementLabel(drawingContext, circleError, new Point(10, 10));
        _ellipseMeasurementTool.DrawPending(drawingContext, toolContext);
        string? ellipseError = _ellipseMeasurementTool.ConstructionError;
        if (!string.IsNullOrEmpty(ellipseError))
            DrawMeasurementLabel(drawingContext, ellipseError, new Point(10, 30));
        _lineMeasurementTool.DrawPending(drawingContext, toolContext, MicrometersPerPixel);
        foreach (var pointer in OfType<DomainPointerAnnotation>())
            _pointerAnnotationTool.Draw(drawingContext, pointer, toolContext, pointer.Id == SelectedMeasurementId);
        _pointerAnnotationTool.DrawPending(drawingContext, toolContext);
        foreach (var textAnnotation in OfType<DomainTextAnnotation>())
            _textAnnotationTool.Draw(drawingContext, textAnnotation, toolContext, textAnnotation.Id == SelectedMeasurementId);
        DrawScaleBar(drawingContext);
        drawingContext.Pop();
    }







    private void DrawScaleBar(DrawingContext context)
    {
        if (!TryGetScaleBarLayout(out Point start, out double lengthPixels, out double lengthMicrometers)) return;
        Point end = new(start.X + lengthPixels, start.Y);
        var shadow = new Pen(new SolidColorBrush(Color.FromArgb(220, 20, 24, 28)), 5);
        var line = new Pen(Brushes.White, 2.6);
        context.DrawLine(shadow, start, end);
        context.DrawLine(line, start, end);
        context.DrawLine(shadow, new Point(start.X, start.Y - 6), new Point(start.X, start.Y + 6));
        context.DrawLine(shadow, new Point(end.X, end.Y - 6), new Point(end.X, end.Y + 6));
        context.DrawLine(line, new Point(start.X, start.Y - 6), new Point(start.X, start.Y + 6));
        context.DrawLine(line, new Point(end.X, end.Y - 6), new Point(end.X, end.Y + 6));
        string label = $"{FormatSignificantDigits(lengthMicrometers)} мкм";
        var text = new FormattedText(label, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface("Segoe UI"), 13, Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        DrawMeasurementLabel(context, label, new Point(start.X + (lengthPixels - text.Width) / 2,
            start.Y - text.Height - 10));
        if (ScaleBarSelected)
        {
            var outline = new Pen(new SolidColorBrush(Color.FromRgb(25, 30, 35)), 1.5);
            var handle = new SolidColorBrush(Color.FromRgb(255, 145, 0));
            context.DrawEllipse(handle, outline, start, 5, 5);
            context.DrawEllipse(handle, outline, end, 5, 5);
        }
    }

    private bool TryGetScaleBarLayout(out Point start, out double lengthPixels, out double lengthMicrometers)
    {
        start = default;
        lengthPixels = lengthMicrometers = 0;
        if (!ScaleBarVisible || !double.IsFinite(MicrometersPerPixel) || MicrometersPerPixel <= 0 ||
            !double.IsFinite(ScaleBarLengthMicrometers) || ScaleBarLengthMicrometers <= 0 ||
            !double.IsFinite(_scale) || _scale <= 0 || RenderSize.Width <= 16 || RenderSize.Height <= 16 ||
            _imageWidth <= 0 || _imageHeight <= 0)
            return false;

        lengthMicrometers = ScaleBarLengthMicrometers;
        lengthPixels = lengthMicrometers / MicrometersPerPixel * _scale;
        double maxLength = Math.Max(1, _imageWidth * _scale - 48);
        if (lengthPixels > maxLength)
        {
            double maxMicrometers = maxLength * MicrometersPerPixel / _scale;
            if (!double.IsFinite(maxMicrometers) || maxMicrometers <= 0) return false;
            double unit = Math.Pow(10, Math.Floor(Math.Log10(maxMicrometers)));
            double scaled = maxMicrometers / unit;
            double nice = scaled >= 5 ? 5 : scaled >= 2 ? 2 : 1;
            lengthMicrometers = nice * unit;
            lengthPixels = lengthMicrometers / MicrometersPerPixel * _scale;
        }
        if (!double.IsFinite(lengthPixels) || lengthPixels <= 0) return false;

        // Позиция линейки хранится в долях размеров изображения (а не области
        // просмотра): ресайз окна и показ/скрытие панелей её на снимке не смещают.
        Point startImage;
        if (ScaleBarPosition is { } position && double.IsFinite(position.X) && double.IsFinite(position.Y))
            startImage = new Point(position.X * _imageWidth, position.Y * _imageHeight);
        else
            startImage = new Point(
                _imageWidth - lengthMicrometers / MicrometersPerPixel - 24 / _scale,
                _imageHeight - 26 / _scale);
        Point startView = ImageToView(startImage);
        double minX = _offsetX + 8;
        double minY = _offsetY + 18;
        double maxX = Math.Max(minX, _offsetX + _imageWidth * _scale - lengthPixels - 8);
        double maxY = Math.Max(minY, _offsetY + _imageHeight * _scale - 12);
        start = new Point(Math.Clamp(startView.X, minX, maxX), Math.Clamp(startView.Y, minY, maxY));
        return true;
    }

    private double GetScaleBarLengthOnScreen()
    {
        return TryGetScaleBarLayout(out _, out double lengthPixels, out _) ? lengthPixels : 0;
    }

    private bool IsScaleBarHit(Point viewPoint)
    {
        if (!TryGetScaleBarLayout(out Point start, out double lengthPixels, out _)) return false;
        return new Rect(start.X - 14, start.Y - 28, lengthPixels + 28, 42).Contains(viewPoint);
    }

    private void BeginScaleBarDrag(Point viewPoint)
    {
        if (!TryGetScaleBarLayout(out Point start, out _, out _) || !Mouse.Capture(this, CaptureMode.Element)) return;
        ClearSelection();
        _isDraggingScaleBar = true;
        ScaleBarSelected = true;
        _scaleBarDragAnchor = viewPoint;
        _scaleBarOriginalStart = start;
        Cursor = Cursors.SizeAll;
    }

    private void UpdateScaleBarDrag(Point viewPoint)
    {
        if (!_isDraggingScaleBar || RenderSize.Width <= 0 || RenderSize.Height <= 0) return;
        double length = GetScaleBarLengthOnScreen();
        if (length <= 0) return;
        Vector delta = viewPoint - _scaleBarDragAnchor;
        Point desired = _scaleBarOriginalStart + delta;
        double minX = _offsetX + 8;
        double minY = _offsetY + 18;
        double x = Math.Clamp(desired.X, minX, Math.Max(minX, _offsetX + _imageWidth * _scale - length - 8));
        double y = Math.Clamp(desired.Y, minY, Math.Max(minY, _offsetY + _imageHeight * _scale - 12));
        Point imagePoint = ViewToImage(new Point(x, y));
        var normalized = new Point(imagePoint.X / _imageWidth, imagePoint.Y / _imageHeight);
        if (ScaleBarPosition == normalized) return;
        SetCurrentValue(ScaleBarPositionProperty, (Point?)normalized);
        BindingOperations.GetBindingExpression(this, ScaleBarPositionProperty)?.UpdateSource();
        InvalidateVisual();
    }

    private void EndScaleBarDrag()
    {
        _isDraggingScaleBar = false;
        if (IsMouseCaptured) ReleaseMouseCapture();
        Cursor = IsLineMeasurementMode || IsCircleMeasurementMode || IsEllipseMeasurementMode ||
            IsFreeContourMeasurementMode || IsRectangleMeasurementMode || IsPolylineMeasurementMode || IsPointerAnnotationMode || IsTextAnnotationMode ? Cursors.Cross : null;
    }



    private void DrawMeasurementLabel(DrawingContext context, string label, Point location)
    {
        var text = new FormattedText(label, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface("Segoe UI"), 13, Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        double x = Math.Clamp(location.X, 2, Math.Max(2, RenderSize.Width - text.Width - 14));
        double y = Math.Clamp(location.Y, 2, Math.Max(2, RenderSize.Height - text.Height - 8));
        var labelRect = new Rect(x, y, text.Width + 12, text.Height + 6);
        context.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(220, 24, 28, 32)), null,
            labelRect, 4, 4);
        context.DrawText(text, new Point(x + 6, y + 3));
    }

    private Point ImageToView(Point imagePoint) =>
        new(_offsetX + imagePoint.X * _scale, _offsetY + imagePoint.Y * _scale);

    private string FormatSignificantDigits(double value)
    {
        if (!double.IsFinite(value) || value <= 0) return "0";
        int digits = Math.Clamp(SignificantDigits, 2, 4);
        int exponent = (int)Math.Floor(Math.Log10(value));
        int decimalPlaces = digits - 1 - exponent;
        if (decimalPlaces < 0)
        {
            double unit = Math.Pow(10, -decimalPlaces);
            double roundedInteger = Math.Round(value / unit, MidpointRounding.AwayFromZero) * unit;
            return roundedInteger.ToString("0", CultureInfo.CurrentCulture);
        }

        decimalPlaces = Math.Clamp(decimalPlaces, 0, 15);
        double rounded = Math.Round(value, decimalPlaces, MidpointRounding.AwayFromZero);
        if (rounded >= Math.Pow(10, exponent + 1))
        {
            exponent++;
            decimalPlaces = digits - 1 - exponent;
            if (decimalPlaces < 0)
            {
                double unit = Math.Pow(10, -decimalPlaces);
                double roundedInteger = Math.Round(value / unit, MidpointRounding.AwayFromZero) * unit;
                return roundedInteger.ToString("0", CultureInfo.CurrentCulture);
            }
            decimalPlaces = Math.Clamp(decimalPlaces, 0, 15);
            rounded = Math.Round(value, decimalPlaces, MidpointRounding.AwayFromZero);
        }
        string format = decimalPlaces == 0 ? "0" : "0." + new string('0', decimalPlaces);
        return rounded.ToString(format, CultureInfo.CurrentCulture);
    }

    private void SetSource(ImageSource? source)
    {
        if (_isPanning) EndPanning();
        if (_lineMeasurementTool.IsConstructing || _lineMeasurementTool.IsDraggingHandle || _circleMeasurementTool.IsDraggingHandle || _ellipseMeasurementTool.IsDraggingHandle ||
            _freeContourMeasurementTool.IsDraggingNode || _rectangleMeasurementTool.IsDraggingHandle || _polylineMeasurementTool.IsDraggingNode || _isDraggingScaleBar ||
            _pointerAnnotationTool.IsConstructing || _draggingAnnotation is not null)
        {
            _lineMeasurementTool.ClearConstruction();
            _lineMeasurementTool.CancelHandleDrag();
            _circleMeasurementTool.CancelHandleDrag();
            _ellipseMeasurementTool.CancelHandleDrag();
            _freeContourMeasurementTool.CancelNodeDrag();
            _rectangleMeasurementTool.CancelHandleDrag();
            _polylineMeasurementTool.CancelNodeDrag();
            _pointerAnnotationTool.ClearConstruction();
            _draggingAnnotation = null;
            _isDraggingScaleBar = false;
            if (IsMouseCaptured) ReleaseMouseCapture();
        }
        _circleMeasurementTool.ClearConstruction();
        _ellipseMeasurementTool.ClearConstruction();
        _freeContourMeasurementTool.ClearConstruction();
        _rectangleMeasurementTool.ClearConstruction();
        _polylineMeasurementTool.ClearConstruction();
        _pointerAnnotationTool.ClearConstruction();
        bool preserveZoom = source is BitmapSource bitmapSource
            && bitmapSource.PixelWidth == _imageWidth
            && bitmapSource.PixelHeight == _imageHeight
            && _imageWidth > 0 && _imageHeight > 0;
        if (_liveBitmap is not null) _liveBitmap.Changed -= OnLiveBitmapChanged;
        _liveBitmap = source as WriteableBitmap;
        if (_liveBitmap is not null) _liveBitmap.Changed += OnLiveBitmapChanged;

        if (source is BitmapSource bitmap)
        {
            _imageWidth = bitmap.PixelWidth;
            _imageHeight = bitmap.PixelHeight;
        }
        else if (source is not null && source.Width > 0 && source.Height > 0)
        {
            _imageWidth = source.Width;
            _imageHeight = source.Height;
        }
        else
        {
            _imageWidth = _imageHeight = 0;
        }

        if (!preserveZoom) _zoomFactor = 1;
        InvalidateMeasure();
        FitToViewport(RenderSize, resetZoom: !preserveZoom);
        UpdateScrollBars(RenderSize);
        InvalidateVisual();
    }

    private void FitToViewport(Size viewport, bool resetZoom)
    {
        if (_imageWidth <= 0 || _imageHeight <= 0 || viewport.Width <= 0 || viewport.Height <= 0) return;
        double oldZoom = _zoomFactor;
        _fitScale = Math.Min(viewport.Width / _imageWidth, viewport.Height / _imageHeight);
        if (!double.IsFinite(_fitScale) || _fitScale <= 0) return;

        _zoomFactor = resetZoom ? 1 : Math.Clamp(oldZoom, 1, MaxZoomFactor);
        _scale = _fitScale * _zoomFactor;
        CenterImage(viewport);
        UpdateScrollBars(viewport);
        PublishZoomFactor();
    }

    private void CenterImage(Size viewport)
    {
        _offsetX = (viewport.Width - _imageWidth * _scale) / 2;
        _offsetY = (viewport.Height - _imageHeight * _scale) / 2;
    }

    private void OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (_imageWidth <= 0 || _imageHeight <= 0 || _fitScale <= 0) return;

        Point cursor = e.GetPosition(this);
        double imageX = (cursor.X - _offsetX) / _scale;
        double imageY = (cursor.Y - _offsetY) / _scale;
        double multiplier = e.Delta > 0 ? ZoomStep : 1 / ZoomStep;
        double nextZoom = Math.Clamp(_zoomFactor * multiplier, 1, MaxZoomFactor);
        if (Math.Abs(nextZoom - _zoomFactor) < 0.0001) return;

        _zoomFactor = nextZoom;
        _scale = _fitScale * _zoomFactor;
        if (_zoomFactor == 1)
        {
            CenterImage(RenderSize);
        }
        else
        {
            // Keep the same image pixel under the cursor after changing scale.
            _offsetX = cursor.X - imageX * _scale;
            _offsetY = cursor.Y - imageY * _scale;
        }

        PublishZoomFactor();
        UpdateScrollBars(RenderSize);
        InvalidateVisual();
        e.Handled = true;
    }

    private void OnPreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Right)
        {
            // Незавершённому контуру/ломаной ПКМ по-прежнему завершает построение;
            // во всех прочих случаях с активным режимом ПКМ отключает режим
            // (аналог отжатия кнопки инструмента на левой панели).
            if (IsFreeContourMeasurementMode && _freeContourMeasurementTool.PendingPointCount > 0)
            {
                CompleteFreeContour();
                e.Handled = true;
                return;
            }
            if (IsPolylineMeasurementMode && _polylineMeasurementTool.PendingPointCount > 0)
            {
                CompletePolyline();
                e.Handled = true;
                return;
            }
            if (ActiveMeasurementTool != MeasurementToolKind.None)
            {
                RaiseEvent(new RoutedEventArgs(MeasurementModeDeactivateRequestedEvent, this));
                e.Handled = true;
                return;
            }
        }
        if (e.ChangedButton != MouseButton.Left || e.ButtonState != MouseButtonState.Pressed) return;
        if (_horizontalScrollBar.IsMouseOver || _verticalScrollBar.IsMouseOver)
        {
            ClearSelection();
            return;
        }
        if (_imageWidth <= 0 || _imageHeight <= 0 || _scale <= 0) return;

        Point viewPoint = e.GetPosition(this);
        if (IsScaleBarHit(viewPoint))
        {
            BeginScaleBarDrag(viewPoint);
            e.Handled = true;
            return;
        }
        var imageBounds = new Rect(_offsetX, _offsetY, _imageWidth * _scale, _imageHeight * _scale);
        if (!imageBounds.Contains(viewPoint))
        {
            ClearSelection();
            return;
        }
        if (FindDisplacementCurveAt(viewPoint) is { } displacementCurve &&
            Mouse.Capture(this, CaptureMode.Element))
        {
            ClearSelection();
            SelectedPolylineId = displacementCurve.Id;
            _polylineMeasurementTool.BeginPolylineDrag(displacementCurve.Id, displacementCurve,
                ViewToImage(viewPoint));
            Focus();
            Cursor = Cursors.SizeAll;
            InvalidateVisual();
            e.Handled = true;
            return;
        }
        if (SelectedCircleId is not null && FindSelectedCircleHandleAt(viewPoint) is { } circleHandle &&
            double.IsFinite(MicrometersPerPixel) && MicrometersPerPixel > 0)
        {
            BeginSelectedCircleHandleDrag(circleHandle, viewPoint);
            e.Handled = true;
            return;
        }
        if (SelectedLineId is not null && FindSelectedHandleAt(viewPoint) is { } lineHandle &&
            double.IsFinite(MicrometersPerPixel) && MicrometersPerPixel > 0)
        {
            BeginSelectedHandleDrag(lineHandle, viewPoint);
            e.Handled = true;
            return;
        }
        if (SelectedPointerId is not null && FindSelectedPointerHandleAt(viewPoint) is { } pointerHandle &&
            OfType<DomainPointerAnnotation>().FirstOrDefault(item => item.Id == SelectedPointerId) is { } selectedPointer)
        {
            if (IsSecondAnnotationClick(selectedPointer.Id, viewPoint, e.ClickCount))
            {
                EditAnnotationText(selectedPointer);
                e.Handled = true;
                return;
            }
            BeginAnnotationDrag(selectedPointer, pointerHandle, viewPoint);
            e.Handled = true;
            return;
        }
        if (SelectedTextId is not null && FindTextAt(viewPoint) is { } selectedTextAnnotation &&
            selectedTextAnnotation.Id == SelectedTextId)
        {
            if (IsSecondAnnotationClick(selectedTextAnnotation.Id, viewPoint, e.ClickCount))
            {
                EditAnnotationText(selectedTextAnnotation);
                e.Handled = true;
                return;
            }
            BeginAnnotationDrag(selectedTextAnnotation, 0, viewPoint);
            e.Handled = true;
            return;
        }
        if (SelectedEllipseId is not null && FindSelectedEllipseHandleAt(viewPoint) is { } ellipseHandle &&
            double.IsFinite(MicrometersPerPixel) && MicrometersPerPixel > 0)
        {
            BeginSelectedEllipseHandleDrag(ellipseHandle, viewPoint);
            e.Handled = true;
            return;
        }
        if (SelectedRectangleId is not null && FindSelectedRectangleHandleAt(viewPoint) is { } rectangleHandle &&
            double.IsFinite(MicrometersPerPixel) && MicrometersPerPixel > 0)
        {
            BeginRectangleHandleDrag(rectangleHandle, viewPoint);
            e.Handled = true;
            return;
        }
        if (SelectedPolylineId is not null && FindSelectedPolylineNodeAt(viewPoint) is { } polylineNode &&
            double.IsFinite(MicrometersPerPixel) && MicrometersPerPixel > 0)
        {
            BeginPolylineNodeDrag(polylineNode);
            e.Handled = true;
            return;
        }
        if (SelectedFreeContourId is not null && FindSelectedFreeContourNodeAt(viewPoint) is { } contourNode &&
            double.IsFinite(MicrometersPerPixel) && MicrometersPerPixel > 0)
        {
            BeginFreeContourNodeDrag(contourNode);
            e.Handled = true;
            return;
        }

        if (FindTextAt(viewPoint) is { } textAnnotation)
        {
            ClearSelection();
            SelectedTextId = textAnnotation.Id;
            Focus();
            _ = IsSecondAnnotationClick(textAnnotation.Id, viewPoint, e.ClickCount);
            BeginAnnotationDrag(textAnnotation, 0, viewPoint);
            e.Handled = true;
            return;
        }
        if (FindPointerAt(viewPoint) is { } pointerAnnotation)
        {
            ClearSelection();
            SelectedPointerId = pointerAnnotation.Id;
            Focus();
            _ = IsSecondAnnotationClick(pointerAnnotation.Id, viewPoint, e.ClickCount);
            int pointerDragHandle = _pointerAnnotationTool.HitTestHandle(
                pointerAnnotation, viewPoint, CreateMeasurementToolContext()) ?? PointerAnnotationTool.MoveHandle;
            BeginAnnotationDrag(pointerAnnotation, pointerDragHandle, viewPoint);
            e.Handled = true;
            return;
        }
        if (FindPolylineAt(viewPoint) is { } polyline)
        {
            ClearSelection();
            SelectedPolylineId = polyline.Id;
            Focus();
            if (polyline.IsDisplacementCurve && Mouse.Capture(this, CaptureMode.Element))
            {
                _polylineMeasurementTool.BeginPolylineDrag(polyline.Id, polyline, ViewToImage(viewPoint));
                Cursor = Cursors.SizeAll;
            }
            else
                Cursor = Cursors.Hand;
            InvalidateVisual();
            e.Handled = true;
            return;
        }
        if (FindRectangleAt(viewPoint) is { } rectangle)
        {
            ClearSelection();
            SelectedRectangleId = rectangle.Id;
            Focus();
            Cursor = Cursors.Hand;
            InvalidateVisual();
            e.Handled = true;
            return;
        }
        if (FindFreeContourAt(viewPoint) is { } freeContour)
        {
            ClearSelection();
            SelectedFreeContourId = freeContour.Id;
            Focus();
            Cursor = Cursors.Hand;
            InvalidateVisual();
            e.Handled = true;
            return;
        }
        if (FindEllipseAt(viewPoint) is { } ellipse)
        {
            ClearSelection();
            SelectedEllipseId = ellipse.Id;
            Focus();
            Cursor = Cursors.Hand;
            InvalidateVisual();
            e.Handled = true;
            return;
        }
        if (FindCircleAt(viewPoint) is { } circle)
        {
            ClearSelection();
            SelectedCircleId = circle.Id;
            Focus();
            Cursor = Cursors.Hand;
            InvalidateVisual();
            e.Handled = true;
            return;
        }
        if (FindLineAt(viewPoint) is { } line)
        {
            ClearSelection();
            SelectedLineId = line.Id;
            Focus();
            Cursor = Cursors.Hand;
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        if (SelectedLineId is not null || SelectedCircleId is not null || SelectedEllipseId is not null ||
            SelectedFreeContourId is not null || SelectedRectangleId is not null || SelectedPolylineId is not null ||
            SelectedPointerId is not null || SelectedTextId is not null || ScaleBarSelected)
        {
            ClearSelection();
            e.Handled = true;
            return;
        }

        if (IsCircleMeasurementMode)
        {
            if (!double.IsFinite(MicrometersPerPixel) || MicrometersPerPixel <= 0) return;
            AddCircleConstructionPoint(ViewToImage(viewPoint));
            e.Handled = true;
            return;
        }
        if (IsEllipseMeasurementMode)
        {
            if (!double.IsFinite(MicrometersPerPixel) || MicrometersPerPixel <= 0) return;
            AddEllipseConstructionPoint(ViewToImage(viewPoint));
            e.Handled = true;
            return;
        }
        if (IsFreeContourMeasurementMode)
        {
            if (!double.IsFinite(MicrometersPerPixel) || MicrometersPerPixel <= 0) return;
            AddFreeContourPoint(ViewToImage(viewPoint));
            e.Handled = true;
            return;
        }
        if (IsRectangleMeasurementMode)
        {
            if (!double.IsFinite(MicrometersPerPixel) || MicrometersPerPixel <= 0) return;
            AddRectangleConstructionPoint(ViewToImage(viewPoint));
            e.Handled = true;
            return;
        }
        if (IsPolylineMeasurementMode)
        {
            if (!double.IsFinite(MicrometersPerPixel) || MicrometersPerPixel <= 0) return;
            AddPolylinePoint(ViewToImage(viewPoint));
            e.Handled = true;
            return;
        }
        if (IsTextAnnotationMode)
        {
            string? annotationText = PromptAnnotationText("Текст аннотации", string.Empty);
            if (!string.IsNullOrWhiteSpace(annotationText))
            {
                Point textImagePoint = ViewToImage(viewPoint);
                var newTextAnnotation = new DomainTextAnnotation(Guid.NewGuid(),
                    textImagePoint.X / _imageWidth, textImagePoint.Y / _imageHeight, annotationText.Trim());
                Measurements?.Add(newTextAnnotation);
                ClearSelection();
                SelectedTextId = newTextAnnotation.Id;
                Focus();
                InvalidateVisual();
            }
            e.Handled = true;
            return;
        }
        if (IsPointerAnnotationMode)
        {
            if (!Mouse.Capture(this, CaptureMode.Element)) return;
            _pointerAnnotationTool.BeginConstruction(ViewToImage(viewPoint));
            Cursor = Cursors.Cross;
            InvalidateVisual();
            e.Handled = true;
            return;
        }
        if (IsLineMeasurementMode)
        {
            if (!double.IsFinite(MicrometersPerPixel) || MicrometersPerPixel <= 0) return;
            if (!Mouse.Capture(this, CaptureMode.Element)) return;
            _lineMeasurementTool.BeginConstruction(ViewToImage(viewPoint));
            Cursor = Cursors.Cross;
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        if (!CanPan(RenderSize) || !Mouse.Capture(this, CaptureMode.Element)) return;
        _isPanning = true;
        _lastPanPoint = viewPoint;
        Cursor = Cursors.SizeAll;
        e.Handled = true;
    }

    private void OnPreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (_isDraggingScaleBar)
        {
            UpdateScaleBarDrag(e.GetPosition(this));
            if (Mouse.LeftButton != MouseButtonState.Pressed) EndScaleBarDrag();
            e.Handled = true;
            return;
        }
        if (_draggingAnnotation is not null)
        {
            UpdateAnnotationDrag(e.GetPosition(this));
            if (Mouse.LeftButton != MouseButtonState.Pressed) EndAnnotationDrag();
            e.Handled = true;
            return;
        }
        if (_rectangleMeasurementTool.IsDraggingHandle)
        {
            UpdateRectangleHandle(e.GetPosition(this));
            if (Mouse.LeftButton != MouseButtonState.Pressed) EndRectangleHandleDrag();
            e.Handled = true;
            return;
        }
        if (_polylineMeasurementTool.IsDraggingNode)
        {
            UpdateDraggedPolylineNode(e.GetPosition(this));
            if (Mouse.LeftButton != MouseButtonState.Pressed) EndPolylineNodeDrag();
            e.Handled = true;
            return;
        }
        if (_freeContourMeasurementTool.IsDraggingNode)
        {
            UpdateDraggedFreeContourNode(e.GetPosition(this));
            if (Mouse.LeftButton != MouseButtonState.Pressed)
                EndFreeContourNodeDrag();
            e.Handled = true;
            return;
        }
        if (_ellipseMeasurementTool.IsDraggingHandle)
        {
            UpdateSelectedEllipseHandle(e.GetPosition(this));
            if (Mouse.LeftButton != MouseButtonState.Pressed)
                EndSelectedEllipseHandleDrag();
            e.Handled = true;
            return;
        }
        if (_circleMeasurementTool.IsDraggingHandle)
        {
            UpdateSelectedCircleHandle(e.GetPosition(this));
            if (Mouse.LeftButton != MouseButtonState.Pressed)
                EndSelectedCircleHandleDrag();
            e.Handled = true;
            return;
        }
        if (_lineMeasurementTool.IsDraggingHandle)
        {
            UpdateSelectedLineHandle(e.GetPosition(this));
            if (Mouse.LeftButton != MouseButtonState.Pressed)
                EndSelectedLineHandleDrag();
            e.Handled = true;
            return;
        }
        if (_pointerAnnotationTool.IsConstructing)
        {
            _pointerAnnotationTool.UpdateConstruction(ViewToImage(e.GetPosition(this)));
            InvalidateVisual();
            e.Handled = true;
            return;
        }
        if (_lineMeasurementTool.IsConstructing)
        {
            if (Mouse.LeftButton != MouseButtonState.Pressed)
            {
                CompleteLine();
                return;
            }
            _lineMeasurementTool.UpdateConstruction(ViewToImage(e.GetPosition(this)));
            InvalidateVisual();
            e.Handled = true;
            return;
        }
        if (!_isPanning)
        {
            Point pointer = e.GetPosition(this);
            Cursor = IsScaleBarHit(pointer) || FindDisplacementCurveAt(pointer) is not null ||
                FindSelectedPolylineNodeAt(pointer) is not null || FindSelectedRectangleHandleAt(pointer) is not null ||
                FindSelectedFreeContourNodeAt(pointer) is not null || FindSelectedEllipseHandleAt(pointer) is not null ||
                FindSelectedCircleHandleAt(pointer) is not null || FindSelectedHandleAt(pointer) is not null ||
                FindSelectedPointerHandleAt(pointer) is not null ||
                (SelectedTextId is not null && FindTextAt(pointer) is not null)
                ? Cursors.SizeAll
                : FindTextAt(pointer) is not null || FindPointerAt(pointer) is not null ||
                    FindPolylineAt(pointer) is not null || FindRectangleAt(pointer) is not null ||
                    FindFreeContourAt(pointer) is not null || FindEllipseAt(pointer) is not null ||
                    FindCircleAt(pointer) is not null || FindLineAt(pointer) is not null
                    ? Cursors.Hand
                    : IsLineMeasurementMode || IsCircleMeasurementMode || IsEllipseMeasurementMode ||
                        IsFreeContourMeasurementMode || IsRectangleMeasurementMode || IsPolylineMeasurementMode || IsPointerAnnotationMode || IsTextAnnotationMode ? Cursors.Cross : null;
            if (IsLineMeasurementMode || IsCircleMeasurementMode || IsEllipseMeasurementMode ||
                IsFreeContourMeasurementMode || IsRectangleMeasurementMode || IsPolylineMeasurementMode || IsPointerAnnotationMode || IsTextAnnotationMode) return;
        }
        if (!_isPanning) return;
        if (Mouse.LeftButton != MouseButtonState.Pressed)
        {
            EndPanning();
            return;
        }

        Point current = e.GetPosition(this);
        _offsetX += current.X - _lastPanPoint.X;
        _offsetY += current.Y - _lastPanPoint.Y;
        _lastPanPoint = current;
        ConstrainOffsets(RenderSize);
        UpdateScrollBars(RenderSize);
        InvalidateVisual();
        e.Handled = true;
    }

    private void OnPreviewMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left) return;
        if (_isDraggingScaleBar)
        {
            UpdateScaleBarDrag(e.GetPosition(this));
            EndScaleBarDrag();
            e.Handled = true;
            return;
        }
        if (_draggingAnnotation is not null)
        {
            UpdateAnnotationDrag(e.GetPosition(this));
            EndAnnotationDrag();
            e.Handled = true;
            return;
        }
        if (_rectangleMeasurementTool.IsDraggingHandle)
        {
            UpdateRectangleHandle(e.GetPosition(this));
            EndRectangleHandleDrag();
            e.Handled = true;
            return;
        }
        if (_polylineMeasurementTool.IsDraggingNode)
        {
            UpdateDraggedPolylineNode(e.GetPosition(this));
            EndPolylineNodeDrag();
            e.Handled = true;
            return;
        }
        if (_freeContourMeasurementTool.IsDraggingNode)
        {
            UpdateDraggedFreeContourNode(e.GetPosition(this));
            EndFreeContourNodeDrag();
            e.Handled = true;
            return;
        }
        if (_ellipseMeasurementTool.IsDraggingHandle)
        {
            UpdateSelectedEllipseHandle(e.GetPosition(this));
            EndSelectedEllipseHandleDrag();
            e.Handled = true;
            return;
        }
        if (_circleMeasurementTool.IsDraggingHandle)
        {
            UpdateSelectedCircleHandle(e.GetPosition(this));
            EndSelectedCircleHandleDrag();
            e.Handled = true;
            return;
        }
        if (_lineMeasurementTool.IsDraggingHandle)
        {
            UpdateSelectedLineHandle(e.GetPosition(this));
            EndSelectedLineHandleDrag();
            e.Handled = true;
            return;
        }
        if (_pointerAnnotationTool.IsConstructing)
        {
            _pointerAnnotationTool.UpdateConstruction(ViewToImage(e.GetPosition(this)));
            CompletePointer();
            e.Handled = true;
            return;
        }
        if (_lineMeasurementTool.IsConstructing)
        {
            _lineMeasurementTool.UpdateConstruction(ViewToImage(e.GetPosition(this)));
            CompleteLine();
            e.Handled = true;
            return;
        }
        if (!_isPanning) return;
        EndPanning();
        e.Handled = true;
    }

    private void ClearSelection()
    {
        SelectedLineId = null;
        SelectedCircleId = null;
        SelectedEllipseId = null;
        SelectedFreeContourId = null;
        SelectedRectangleId = null;
        SelectedPolylineId = null;
        SelectedPointerId = null;
        SelectedTextId = null;
        ScaleBarSelected = false;
    }

    private void AddCircleConstructionPoint(Point point)
    {
        DomainCircleMeasurement? circle = _circleMeasurementTool.AddConstructionPoint(
            Guid.NewGuid(), point, _imageWidth, _imageHeight, MicrometersPerPixel);
        if (circle is not null) Measurements?.Add(circle);
        InvalidateVisual();
    }

    private void AddEllipseConstructionPoint(Point point)
    {
        DomainEllipseMeasurement? ellipse = _ellipseMeasurementTool.AddConstructionPoint(
            Guid.NewGuid(), point, _imageWidth, _imageHeight, MicrometersPerPixel);
        if (ellipse is not null) Measurements?.Add(ellipse);
        InvalidateVisual();
    }

    private void AddRectangleConstructionPoint(Point point)
    {
        DomainRectangleMeasurement? rectangle = _rectangleMeasurementTool.AddConstructionPoint(
            Guid.NewGuid(), point, _imageWidth, _imageHeight, MicrometersPerPixel);
        if (rectangle is not null) Measurements?.Add(rectangle);
        InvalidateVisual();
    }

    private void AddPolylinePoint(Point point)
    {
        if (_polylineMeasurementTool.AddConstructionPoint(point)) InvalidateVisual();
    }

    private void CompletePolyline()
    {
        if (_polylineMeasurementTool.TryCompleteConstruction(Guid.NewGuid(), _imageWidth, _imageHeight,
            MicrometersPerPixel, out DomainPolylineMeasurement? polyline) && polyline is not null)
            Measurements?.Add(polyline);
        InvalidateVisual();
    }


    private void AddFreeContourPoint(Point point)
    {
        _freeContourMeasurementTool.AddConstructionPoint(point);
        InvalidateVisual();
    }

    private void CompleteFreeContour()
    {
        if (_freeContourMeasurementTool.TryCompleteConstruction(Guid.NewGuid(),
            _imageWidth, _imageHeight, MicrometersPerPixel,
            out DomainFreeContourMeasurement? contour) && contour is not null)
            Measurements?.Add(contour);
        InvalidateVisual();
    }






    private DomainCircleMeasurement? FindCircleAt(Point viewPoint)
    {
        MeasurementToolContext context = CreateMeasurementToolContext();
        DomainCircleMeasurement[] circles = OfType<DomainCircleMeasurement>().ToArray();
        for (int i = circles.Length - 1; i >= 0; i--)
            if (_circleMeasurementTool.HitTest(circles[i], viewPoint, context)) return circles[i];
        return null;
    }

    private int? FindSelectedCircleHandleAt(Point viewPoint)
    {
        if (SelectedCircleId is not { } selectedId) return null;
        var circle = OfType<DomainCircleMeasurement>().FirstOrDefault(item => item.Id == selectedId);
        return circle is null ? null : _circleMeasurementTool.HitTestHandle(
            circle, viewPoint, CreateMeasurementToolContext());
    }

    private void BeginSelectedCircleHandleDrag(int handleIndex, Point viewPoint)
    {
        if (SelectedCircleId is not { } selectedId ||
            !Mouse.Capture(this, CaptureMode.Element)) return;
        var circle = OfType<DomainCircleMeasurement>().FirstOrDefault(item => item.Id == selectedId);
        if (circle is null)
        {
            Mouse.Capture(null);
            return;
        }
        _circleMeasurementTool.BeginHandleDrag(selectedId, circle, handleIndex,
            ViewToImage(viewPoint), _imageWidth, _imageHeight);
        Cursor = Cursors.SizeAll;
    }

    private void UpdateSelectedCircleHandle(Point viewPoint)
    {
        if (_circleMeasurementTool.DraggedMeasurementId is not { } id) return;
        var circle = OfType<DomainCircleMeasurement>().FirstOrDefault(item => item.Id == id);
        if (circle is null) return;
        DomainCircleMeasurement updated = _circleMeasurementTool.UpdateHandleDrag(circle,
            ViewToImage(viewPoint), _imageWidth, _imageHeight, MicrometersPerPixel);
        ReplaceMeasurement(updated);
    }

    private void EndSelectedCircleHandleDrag()
    {
        _circleMeasurementTool.CancelHandleDrag();
        if (IsMouseCaptured) ReleaseMouseCapture();
        Cursor = IsLineMeasurementMode || IsCircleMeasurementMode || IsEllipseMeasurementMode || IsFreeContourMeasurementMode || IsRectangleMeasurementMode || IsPolylineMeasurementMode || IsPointerAnnotationMode || IsTextAnnotationMode ? Cursors.Cross : null;
    }

    private DomainRectangleMeasurement? FindRectangleAt(Point viewPoint)
    {
        MeasurementToolContext context = CreateMeasurementToolContext();
        DomainRectangleMeasurement[] rectangles = OfType<DomainRectangleMeasurement>().ToArray();
        for (int i = rectangles.Length - 1; i >= 0; i--)
            if (_rectangleMeasurementTool.HitTest(rectangles[i], viewPoint, context)) return rectangles[i];
        return null;
    }

    private int? FindSelectedRectangleHandleAt(Point viewPoint)
    {
        if (SelectedRectangleId is not { } selectedId) return null;
        var rectangle = OfType<DomainRectangleMeasurement>().FirstOrDefault(item => item.Id == selectedId);
        return rectangle is null ? null : _rectangleMeasurementTool.HitTestHandle(
            rectangle, viewPoint, CreateMeasurementToolContext());
    }

    private void BeginRectangleHandleDrag(int handleIndex, Point viewPoint)
    {
        if (SelectedRectangleId is not { } selectedId ||
            !Mouse.Capture(this, CaptureMode.Element)) return;
        var rectangle = OfType<DomainRectangleMeasurement>().FirstOrDefault(item => item.Id == selectedId);
        if (rectangle is null)
        {
            Mouse.Capture(null);
            return;
        }
        _rectangleMeasurementTool.BeginHandleDrag(selectedId, rectangle, handleIndex,
            ViewToImage(viewPoint), _imageWidth, _imageHeight);
        Cursor = Cursors.SizeAll;
    }

    private void UpdateRectangleHandle(Point viewPoint)
    {
        if (_rectangleMeasurementTool.DraggedMeasurementId is not { } id) return;
        var rectangle = OfType<DomainRectangleMeasurement>().FirstOrDefault(item => item.Id == id);
        if (rectangle is null) return;
        DomainRectangleMeasurement updated = _rectangleMeasurementTool.UpdateHandleDrag(rectangle,
            ViewToImage(viewPoint), _imageWidth, _imageHeight, MicrometersPerPixel);
        ReplaceMeasurement(updated);
    }

    private void EndRectangleHandleDrag()
    {
        _rectangleMeasurementTool.CancelHandleDrag();
        if (IsMouseCaptured) ReleaseMouseCapture();
        Cursor = IsLineMeasurementMode || IsCircleMeasurementMode || IsEllipseMeasurementMode ||
            IsFreeContourMeasurementMode || IsRectangleMeasurementMode || IsPolylineMeasurementMode || IsPointerAnnotationMode || IsTextAnnotationMode ? Cursors.Cross : null;
    }

    private DomainPolylineMeasurement? FindDisplacementCurveAt(Point viewPoint)
    {
        MeasurementToolContext context = CreateMeasurementToolContext();
        DomainPolylineMeasurement[] curves = OfType<DomainPolylineMeasurement>()
            .Where(item => item.IsDisplacementCurve).ToArray();
        for (int curveIndex = curves.Length - 1; curveIndex >= 0; curveIndex--)
        {
            Point[] points = curves[curveIndex].Vertices.Select(point => context.ImageToView(
                new Point(point.X * context.ImageWidth, point.Y * context.ImageHeight))).ToArray();
            for (int index = 1; index < points.Length; index++)
            {
                Point start = points[index - 1];
                Vector segment = points[index] - start;
                double lengthSquared = segment.LengthSquared;
                double t = lengthSquared <= 0 ? 0 : Math.Clamp(
                    Vector.Multiply(viewPoint - start, segment) / lengthSquared, 0, 1);
                if ((viewPoint - (start + t * segment)).Length <= 24)
                    return curves[curveIndex];
            }
        }
        return null;
    }

    private DomainPolylineMeasurement? FindPolylineAt(Point viewPoint)
    {
        MeasurementToolContext context = CreateMeasurementToolContext();
        DomainPolylineMeasurement[] polylines = OfType<DomainPolylineMeasurement>().ToArray();
        for (int i = polylines.Length - 1; i >= 0; i--)
            if (_polylineMeasurementTool.HitTest(polylines[i], viewPoint, context)) return polylines[i];
        return null;
    }

    private int? FindSelectedPolylineNodeAt(Point viewPoint)
    {
        if (SelectedPolylineId is not { } selectedId) return null;
        var polyline = OfType<DomainPolylineMeasurement>().FirstOrDefault(item => item.Id == selectedId);
        return polyline is null ? null : _polylineMeasurementTool.HitTestHandle(
            polyline, viewPoint, CreateMeasurementToolContext());
    }

    private void BeginPolylineNodeDrag(int nodeIndex)
    {
        if (SelectedPolylineId is not { } selectedId ||
            !Mouse.Capture(this, CaptureMode.Element)) return;
        var polyline = OfType<DomainPolylineMeasurement>().FirstOrDefault(item => item.Id == selectedId);
        if (polyline is null || nodeIndex < 0 || nodeIndex >= polyline.Vertices.Length)
        {
            Mouse.Capture(null);
            return;
        }
        _polylineMeasurementTool.BeginNodeDrag(selectedId, polyline, nodeIndex);
        Cursor = Cursors.SizeAll;
    }

    private void UpdateDraggedPolylineNode(Point viewPoint)
    {
        if (_polylineMeasurementTool.DraggedMeasurementId is not { } id) return;
        var polyline = OfType<DomainPolylineMeasurement>().FirstOrDefault(item => item.Id == id);
        if (polyline is null) return;
        DomainPolylineMeasurement? updated = _polylineMeasurementTool.UpdateNodeDrag(polyline,
            ViewToImage(viewPoint), _imageWidth, _imageHeight, MicrometersPerPixel);
        if (updated is not null) ReplaceMeasurement(updated);
    }

    private void EndPolylineNodeDrag()
    {
        _polylineMeasurementTool.CancelNodeDrag();
        if (IsMouseCaptured) ReleaseMouseCapture();
        Cursor = IsLineMeasurementMode || IsCircleMeasurementMode || IsEllipseMeasurementMode ||
            IsFreeContourMeasurementMode || IsRectangleMeasurementMode || IsPolylineMeasurementMode || IsPointerAnnotationMode || IsTextAnnotationMode ? Cursors.Cross : null;
    }

    private DomainFreeContourMeasurement? FindFreeContourAt(Point viewPoint)
    {
        MeasurementToolContext context = CreateMeasurementToolContext();
        DomainFreeContourMeasurement[] contours = OfType<DomainFreeContourMeasurement>().ToArray();
        for (int i = contours.Length - 1; i >= 0; i--)
            if (_freeContourMeasurementTool.HitTest(contours[i], viewPoint, context)) return contours[i];
        return null;
    }

    private int? FindSelectedFreeContourNodeAt(Point viewPoint)
    {
        if (SelectedFreeContourId is not { } selectedId) return null;
        var contour = OfType<DomainFreeContourMeasurement>().FirstOrDefault(item => item.Id == selectedId);
        return contour is null ? null : _freeContourMeasurementTool.HitTestHandle(
            contour, viewPoint, CreateMeasurementToolContext());
    }

    private void BeginFreeContourNodeDrag(int nodeIndex)
    {
        if (SelectedFreeContourId is not { } selectedId ||
            !Mouse.Capture(this, CaptureMode.Element)) return;
        var contour = OfType<DomainFreeContourMeasurement>().FirstOrDefault(item => item.Id == selectedId);
        if (contour is null || nodeIndex < 0 || nodeIndex >= contour.Vertices.Length)
        {
            Mouse.Capture(null);
            return;
        }
        _freeContourMeasurementTool.BeginNodeDrag(selectedId, contour, nodeIndex);
        Cursor = Cursors.SizeAll;
    }

    private void UpdateDraggedFreeContourNode(Point viewPoint)
    {
        if (_freeContourMeasurementTool.DraggedMeasurementId is not { } id) return;
        var contour = OfType<DomainFreeContourMeasurement>().FirstOrDefault(item => item.Id == id);
        if (contour is null) return;
        DomainFreeContourMeasurement? updated = _freeContourMeasurementTool.UpdateNodeDrag(contour,
            ViewToImage(viewPoint), _imageWidth, _imageHeight, MicrometersPerPixel);
        if (updated is not null) ReplaceMeasurement(updated);
    }

    private void EndFreeContourNodeDrag()
    {
        _freeContourMeasurementTool.CancelNodeDrag();
        if (IsMouseCaptured) ReleaseMouseCapture();
        Cursor = IsLineMeasurementMode || IsCircleMeasurementMode || IsEllipseMeasurementMode || IsFreeContourMeasurementMode || IsRectangleMeasurementMode || IsPolylineMeasurementMode || IsPointerAnnotationMode || IsTextAnnotationMode ? Cursors.Cross : null;
    }

    private DomainEllipseMeasurement? FindEllipseAt(Point viewPoint)
    {
        MeasurementToolContext context = CreateMeasurementToolContext();
        DomainEllipseMeasurement[] ellipses = OfType<DomainEllipseMeasurement>().ToArray();
        for (int i = ellipses.Length - 1; i >= 0; i--)
            if (_ellipseMeasurementTool.HitTest(ellipses[i], viewPoint, context)) return ellipses[i];
        return null;
    }

    private int? FindSelectedEllipseHandleAt(Point viewPoint)
    {
        if (SelectedEllipseId is not { } selectedId) return null;
        var ellipse = OfType<DomainEllipseMeasurement>().FirstOrDefault(item => item.Id == selectedId);
        return ellipse is null ? null : _ellipseMeasurementTool.HitTestHandle(
            ellipse, viewPoint, CreateMeasurementToolContext());
    }

    private void BeginSelectedEllipseHandleDrag(int handleIndex, Point viewPoint)
    {
        if (SelectedEllipseId is not { } selectedId ||
            !Mouse.Capture(this, CaptureMode.Element)) return;
        var ellipse = OfType<DomainEllipseMeasurement>().FirstOrDefault(item => item.Id == selectedId);
        if (ellipse is null)
        {
            Mouse.Capture(null);
            return;
        }
        _ellipseMeasurementTool.BeginHandleDrag(selectedId, ellipse, handleIndex,
            ViewToImage(viewPoint), _imageWidth, _imageHeight);
        Cursor = Cursors.SizeAll;
    }

    private void UpdateSelectedEllipseHandle(Point viewPoint)
    {
        if (_ellipseMeasurementTool.DraggedMeasurementId is not { } id) return;
        var ellipse = OfType<DomainEllipseMeasurement>().FirstOrDefault(item => item.Id == id);
        if (ellipse is null) return;
        DomainEllipseMeasurement updated = _ellipseMeasurementTool.UpdateHandleDrag(ellipse,
            ViewToImage(viewPoint), _imageWidth, _imageHeight, MicrometersPerPixel);
        ReplaceMeasurement(updated);
    }

    private void EndSelectedEllipseHandleDrag()
    {
        _ellipseMeasurementTool.CancelHandleDrag();
        if (IsMouseCaptured) ReleaseMouseCapture();
        Cursor = IsLineMeasurementMode || IsCircleMeasurementMode || IsEllipseMeasurementMode || IsFreeContourMeasurementMode || IsRectangleMeasurementMode || IsPolylineMeasurementMode || IsPointerAnnotationMode || IsTextAnnotationMode ? Cursors.Cross : null;
    }

    private DomainLineMeasurement? FindLineAt(Point viewPoint)
    {
        MeasurementToolContext context = CreateMeasurementToolContext();
        DomainLineMeasurement[] lines = OfType<DomainLineMeasurement>().ToArray();
        for (int i = lines.Length - 1; i >= 0; i--)
            if (_lineMeasurementTool.HitTest(lines[i], viewPoint, context)) return lines[i];
        return null;
    }

    private int? FindSelectedHandleAt(Point viewPoint)
    {
        if (SelectedLineId is not { } selectedId) return null;
        var line = OfType<DomainLineMeasurement>().FirstOrDefault(item => item.Id == selectedId);
        return line is null ? null : _lineMeasurementTool.HitTestHandle(
            line, viewPoint, CreateMeasurementToolContext());
    }

    private void BeginSelectedHandleDrag(int handleIndex, Point viewPoint)
    {
        if (SelectedLineId is not { } selectedId ||
            !Mouse.Capture(this, CaptureMode.Element)) return;
        var line = OfType<DomainLineMeasurement>().FirstOrDefault(item => item.Id == selectedId);
        if (line is null)
        {
            Mouse.Capture(null);
            return;
        }
        _lineMeasurementTool.BeginHandleDrag(selectedId, line, handleIndex,
            ViewToImage(viewPoint), _imageWidth, _imageHeight);
        Cursor = Cursors.SizeAll;
    }

    private void UpdateSelectedLineHandle(Point viewPoint)
    {
        if (_lineMeasurementTool.DraggedMeasurementId is not { } id) return;
        var line = OfType<DomainLineMeasurement>().FirstOrDefault(item => item.Id == id);
        if (line is null) return;
        DomainLineMeasurement updated = _lineMeasurementTool.UpdateHandleDrag(line,
            ViewToImage(viewPoint), _imageWidth, _imageHeight, MicrometersPerPixel);
        ReplaceMeasurement(updated);
    }

    private void EndSelectedLineHandleDrag()
    {
        _lineMeasurementTool.CancelHandleDrag();
        if (IsMouseCaptured) ReleaseMouseCapture();
        Cursor = IsLineMeasurementMode || IsCircleMeasurementMode || IsEllipseMeasurementMode || IsFreeContourMeasurementMode || IsRectangleMeasurementMode || IsPolylineMeasurementMode || IsPointerAnnotationMode || IsTextAnnotationMode ? Cursors.Cross : null;
    }

    private DomainPointerAnnotation? FindPointerAt(Point viewPoint)
    {
        MeasurementToolContext context = CreateMeasurementToolContext();
        DomainPointerAnnotation[] pointers = OfType<DomainPointerAnnotation>().ToArray();
        for (int i = pointers.Length - 1; i >= 0; i--)
            if (_pointerAnnotationTool.HitTest(pointers[i], viewPoint, context)) return pointers[i];
        return null;
    }

    private DomainTextAnnotation? FindTextAt(Point viewPoint)
    {
        MeasurementToolContext context = CreateMeasurementToolContext();
        DomainTextAnnotation[] texts = OfType<DomainTextAnnotation>().ToArray();
        for (int i = texts.Length - 1; i >= 0; i--)
            if (_textAnnotationTool.HitTest(texts[i], viewPoint, context)) return texts[i];
        return null;
    }

    private int? FindSelectedPointerHandleAt(Point viewPoint)
    {
        if (SelectedPointerId is not { } selectedId) return null;
        var pointer = OfType<DomainPointerAnnotation>().FirstOrDefault(item => item.Id == selectedId);
        return pointer is null ? null : _pointerAnnotationTool.HitTestHandle(
            pointer, viewPoint, CreateMeasurementToolContext());
    }

    private bool IsSecondAnnotationClick(Guid annotationId, Point viewPoint, int clickCount)
    {
        DateTime now = DateTime.UtcNow;
        bool second = clickCount >= 2
            || (_lastAnnotationClickId == annotationId
                && (now - _lastAnnotationClickUtc).TotalMilliseconds < 600
                && (viewPoint - _lastAnnotationClickPoint).Length < 16);
        _lastAnnotationClickId = annotationId;
        _lastAnnotationClickUtc = now;
        _lastAnnotationClickPoint = viewPoint;
        return second;
    }

    private void BeginAnnotationDrag(IMeasurementFigure figure, int handleIndex, Point viewPoint)
    {
        if (_imageWidth <= 0 || _imageHeight <= 0 || !Mouse.Capture(this, CaptureMode.Element)) return;
        _draggingAnnotation = figure;
        _annotationDragHandle = handleIndex;
        _annotationDragAnchorImage = ViewToImage(viewPoint);
        if (figure is DomainPointerAnnotation pointer)
        {
            _annotationDragOriginalTipImage = new Point(pointer.TipX * _imageWidth, pointer.TipY * _imageHeight);
            _annotationDragOriginalTailImage = new Point(pointer.TailX * _imageWidth, pointer.TailY * _imageHeight);
        }
        else if (figure is DomainTextAnnotation text)
        {
            _annotationDragOriginalTextImage = new Point(text.X * _imageWidth, text.Y * _imageHeight);
        }
        Cursor = Cursors.SizeAll;
    }

    private void UpdateAnnotationDrag(Point viewPoint)
    {
        if (_draggingAnnotation is not { } original || _imageWidth <= 0 || _imageHeight <= 0) return;
        Point current = ViewToImage(viewPoint);
        if (original is DomainPointerAnnotation pointer)
        {
            Point tip = _annotationDragOriginalTipImage;
            Point tail = _annotationDragOriginalTailImage;
            if (_annotationDragHandle == PointerAnnotationTool.TipHandle)
            {
                tip = current;
            }
            else if (_annotationDragHandle == PointerAnnotationTool.TailHandle)
            {
                tail = current;
            }
            else
            {
                Vector delta = current - _annotationDragAnchorImage;
                delta.X = Math.Clamp(delta.X, -Math.Min(tip.X, tail.X), _imageWidth - Math.Max(tip.X, tail.X));
                delta.Y = Math.Clamp(delta.Y, -Math.Min(tip.Y, tail.Y), _imageHeight - Math.Max(tip.Y, tail.Y));
                tip += delta;
                tail += delta;
            }
            ReplaceMeasurement(pointer with
            {
                TipX = tip.X / _imageWidth,
                TipY = tip.Y / _imageHeight,
                TailX = tail.X / _imageWidth,
                TailY = tail.Y / _imageHeight,
            });
        }
        else if (original is DomainTextAnnotation text)
        {
            Point anchor = _annotationDragOriginalTextImage + (current - _annotationDragAnchorImage);
            anchor = new Point(
                Math.Clamp(anchor.X, 0, _imageWidth),
                Math.Clamp(anchor.Y, 0, _imageHeight));
            ReplaceMeasurement(text with
            {
                X = anchor.X / _imageWidth,
                Y = anchor.Y / _imageHeight,
            });
        }
    }

    private void EndAnnotationDrag()
    {
        _draggingAnnotation = null;
        if (IsMouseCaptured) ReleaseMouseCapture();
        Cursor = IsLineMeasurementMode || IsCircleMeasurementMode || IsEllipseMeasurementMode || IsFreeContourMeasurementMode || IsRectangleMeasurementMode || IsPolylineMeasurementMode || IsPointerAnnotationMode || IsTextAnnotationMode ? Cursors.Cross : null;
    }

    private void CompletePointer()
    {
        Point tip = _pointerAnnotationTool.ConstructionTipImage;
        Point tail = _pointerAnnotationTool.ConstructionTailImage;
        // Щелчок без перетаскивания: хвост по умолчанию вверх-вправо от острия.
        if ((tail - tip).Length * _scale < 8)
        {
            tail = new Point(
                Math.Clamp(tip.X + 90 / _scale, 0, _imageWidth),
                Math.Clamp(tip.Y - 60 / _scale, 0, _imageHeight));
        }
        DomainPointerAnnotation? pointer = _pointerAnnotationTool.CreateMeasurement(
            Guid.NewGuid(), tip, tail, _imageWidth, _imageHeight, string.Empty);
        _pointerAnnotationTool.ClearConstruction();
        if (pointer is not null)
        {
            Measurements?.Add(pointer);
            ClearSelection();
            SelectedPointerId = pointer.Id;
        }
        if (IsMouseCaptured) ReleaseMouseCapture();
        Cursor = IsLineMeasurementMode || IsCircleMeasurementMode || IsEllipseMeasurementMode || IsFreeContourMeasurementMode || IsRectangleMeasurementMode || IsPolylineMeasurementMode || IsPointerAnnotationMode || IsTextAnnotationMode ? Cursors.Cross : null;
        InvalidateVisual();
    }

    private void EditAnnotationText(IMeasurementFigure figure)
    {
        string title = figure is DomainPointerAnnotation ? "Подпись указателя" : "Текст аннотации";
        string current = figure switch
        {
            DomainPointerAnnotation pointer => pointer.Text,
            DomainTextAnnotation text => text.Text,
            _ => string.Empty,
        };
        string? result = PromptAnnotationText(title, current);
        if (result is null) return;
        result = result.Trim();
        if (figure is DomainTextAnnotation textAnnotation && result.Length == 0)
        {
            if (Measurements is not null)
            {
                for (int i = 0; i < Measurements.Count; i++)
                {
                    if (Measurements[i].GetType() == typeof(DomainTextAnnotation) && Measurements[i].Id == textAnnotation.Id)
                    {
                        Measurements.RemoveAt(i);
                        break;
                    }
                }
            }
        }
        else if (figure is DomainPointerAnnotation pointerAnnotation)
        {
            ReplaceMeasurement(pointerAnnotation with { Text = result });
        }
        else if (figure is DomainTextAnnotation textAnnotation2)
        {
            ReplaceMeasurement(textAnnotation2 with { Text = result });
        }
        InvalidateVisual();
    }

    private string? PromptAnnotationText(string title, string initialText) =>
        AnnotationTextDialog.Prompt(Window.GetWindow(this), title, initialText);

    private Point ViewToImage(Point viewPoint) => new(
        Math.Clamp((viewPoint.X - _offsetX) / _scale, 0, _imageWidth),
        Math.Clamp((viewPoint.Y - _offsetY) / _scale, 0, _imageHeight));

    private void CompleteLine()
    {
        if (_lineMeasurementTool.TryCompleteConstruction(Guid.NewGuid(), _imageWidth, _imageHeight,
            MicrometersPerPixel, out DomainLineMeasurement? line) && line is not null)
            Measurements?.Add(line);
        if (IsMouseCaptured) ReleaseMouseCapture();
        Cursor = IsLineMeasurementMode || IsCircleMeasurementMode || IsEllipseMeasurementMode || IsFreeContourMeasurementMode || IsRectangleMeasurementMode || IsPolylineMeasurementMode || IsPointerAnnotationMode || IsTextAnnotationMode ? Cursors.Cross : null;
        InvalidateVisual();
    }

    private void OnLostMouseCapture(object sender, MouseEventArgs e)
    {
        _lineMeasurementTool.ClearConstruction();
        _lineMeasurementTool.CancelHandleDrag();
        _circleMeasurementTool.CancelHandleDrag();
        _ellipseMeasurementTool.CancelHandleDrag();
        _rectangleMeasurementTool.CancelHandleDrag();
        _polylineMeasurementTool.CancelNodeDrag();
        _freeContourMeasurementTool.CancelNodeDrag();
        _pointerAnnotationTool.ClearConstruction();
        _draggingAnnotation = null;
        _isPanning = false;
        _isDraggingScaleBar = false;
        Cursor = IsLineMeasurementMode || IsCircleMeasurementMode || IsEllipseMeasurementMode || IsFreeContourMeasurementMode || IsRectangleMeasurementMode || IsPolylineMeasurementMode || IsPointerAnnotationMode || IsTextAnnotationMode ? Cursors.Cross : null;
        InvalidateVisual();
    }

    private void EndPanning()
    {
        _isPanning = false;
        Cursor = IsLineMeasurementMode || IsCircleMeasurementMode || IsEllipseMeasurementMode || IsFreeContourMeasurementMode || IsRectangleMeasurementMode || IsPolylineMeasurementMode || IsPointerAnnotationMode || IsTextAnnotationMode ? Cursors.Cross : null;
        if (IsMouseCaptured) ReleaseMouseCapture();
    }

    private bool CanPan(Size viewport) =>
        _imageWidth * _scale > viewport.Width + 0.5 || _imageHeight * _scale > viewport.Height + 0.5;

    private void ConstrainOffsets(Size viewport)
    {
        double scaledWidth = _imageWidth * _scale;
        double scaledHeight = _imageHeight * _scale;
        _offsetX = scaledWidth <= viewport.Width
            ? (viewport.Width - scaledWidth) / 2
            : Math.Clamp(_offsetX, viewport.Width - scaledWidth, 0);
        _offsetY = scaledHeight <= viewport.Height
            ? (viewport.Height - scaledHeight) / 2
            : Math.Clamp(_offsetY, viewport.Height - scaledHeight, 0);
    }

    private void UpdateScrollBars(Size viewport)
    {
        double scaledWidth = _imageWidth * _scale;
        double scaledHeight = _imageHeight * _scale;
        bool showHorizontal = scaledWidth > viewport.Width + 0.5;
        bool showVertical = scaledHeight > viewport.Height + 0.5;

        _updatingScrollBars = true;
        try
        {
            _horizontalScrollBar.Visibility = showHorizontal ? Visibility.Visible : Visibility.Collapsed;
            _verticalScrollBar.Visibility = showVertical ? Visibility.Visible : Visibility.Collapsed;

            double horizontalMin = Math.Min(0, viewport.Width - scaledWidth);
            double horizontalMax = Math.Max(0, viewport.Width - scaledWidth);
            double horizontalRange = horizontalMax - horizontalMin;
            _horizontalScrollBar.Minimum = 0;
            _horizontalScrollBar.Maximum = horizontalRange;
            _horizontalScrollBar.ViewportSize = viewport.Width;
            _horizontalScrollBar.SmallChange = 24;
            _horizontalScrollBar.LargeChange = Math.Max(1, viewport.Width * 0.9);
            _horizontalScrollBar.Value = Math.Clamp(_offsetX - horizontalMin, 0, horizontalRange);

            double verticalMin = Math.Min(0, viewport.Height - scaledHeight);
            double verticalMax = Math.Max(0, viewport.Height - scaledHeight);
            double verticalRange = verticalMax - verticalMin;
            _verticalScrollBar.Minimum = 0;
            _verticalScrollBar.Maximum = verticalRange;
            _verticalScrollBar.ViewportSize = viewport.Height;
            _verticalScrollBar.SmallChange = 24;
            _verticalScrollBar.LargeChange = Math.Max(1, viewport.Height * 0.9);
            _verticalScrollBar.Value = Math.Clamp(_offsetY - verticalMin, 0, verticalRange);
        }
        finally
        {
            _updatingScrollBars = false;
        }
        PublishViewportRect();
    }

    private void OnHorizontalScrollBarValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_updatingScrollBars) return;
        double scaledWidth = _imageWidth * _scale;
        double minOffset = Math.Min(0, RenderSize.Width - scaledWidth);
        double range = Math.Max(0, scaledWidth - RenderSize.Width);
        _offsetX = minOffset + Math.Clamp(e.NewValue, 0, range);
        PublishViewportRect();
        InvalidateVisual();
    }

    private void OnVerticalScrollBarValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_updatingScrollBars) return;
        double scaledHeight = _imageHeight * _scale;
        double minOffset = Math.Min(0, RenderSize.Height - scaledHeight);
        double range = Math.Max(0, scaledHeight - RenderSize.Height);
        _offsetY = minOffset + Math.Clamp(e.NewValue, 0, range);
        PublishViewportRect();
        InvalidateVisual();
    }

    private void OnLiveBitmapChanged(object? sender, EventArgs e) => InvalidateVisual();
}
