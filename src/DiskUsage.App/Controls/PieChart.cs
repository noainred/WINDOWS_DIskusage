using System.Collections;
using System.Collections.Specialized;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace DiskUsage.App.Controls;

/// <summary>조각을 클릭하면 발생하는 이벤트의 인자.</summary>
public sealed class PieChartSliceEventArgs : EventArgs
{
    public PieChartSliceEventArgs(IPieChartItem item)
    {
        Item = item;
    }

    public IPieChartItem Item { get; }
}

/// <summary>
/// 외부 라이브러리 없이 직접 그리는 도넛형 파이 차트.
///
/// 조각마다 Shape 를 만들지 않고 <see cref="OnRender"/> 에서 한 번에 그린다.
/// 시각 트리에 요소가 늘어나지 않으므로 조각 수가 많아도 가볍고,
/// 마우스 위치는 각도·반지름 계산으로 판정해 히트 테스트도 O(조각 수) 로 끝난다.
/// </summary>
public sealed class PieChart : FrameworkElement
{
    public static readonly DependencyProperty ItemsSourceProperty = DependencyProperty.Register(
        nameof(ItemsSource),
        typeof(IEnumerable),
        typeof(PieChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnItemsSourceChanged));

    public static readonly DependencyProperty SelectedItemProperty = DependencyProperty.Register(
        nameof(SelectedItem),
        typeof(object),
        typeof(PieChart),
        new FrameworkPropertyMetadata(
            null,
            FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

    public static readonly DependencyProperty CenterTitleProperty = DependencyProperty.Register(
        nameof(CenterTitle),
        typeof(string),
        typeof(PieChart),
        new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty CenterSubtitleProperty = DependencyProperty.Register(
        nameof(CenterSubtitle),
        typeof(string),
        typeof(PieChart),
        new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty EmptyTextProperty = DependencyProperty.Register(
        nameof(EmptyText),
        typeof(string),
        typeof(PieChart),
        new FrameworkPropertyMetadata("표시할 항목이 없습니다.", FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty HoleRatioProperty = DependencyProperty.Register(
        nameof(HoleRatio),
        typeof(double),
        typeof(PieChart),
        new FrameworkPropertyMetadata(0.55, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty SeparatorBrushProperty = DependencyProperty.Register(
        nameof(SeparatorBrush),
        typeof(Brush),
        typeof(PieChart),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

    private const double StartAngle = -90;
    private const double MinLabelSweep = 16;
    private const double PopOutDistance = 7;

    private readonly List<IPieChartItem> _items = new();
    private readonly List<double> _startAngles = new();
    private readonly List<double> _sweepAngles = new();

    private INotifyCollectionChanged? _observable;
    private Point _center;
    private double _outerRadius;
    private double _innerRadius;
    private int _hoverIndex = -1;

    /// <summary>조각을 클릭했을 때 발생한다.</summary>
    public event EventHandler<PieChartSliceEventArgs>? SliceClicked;

    public IEnumerable? ItemsSource
    {
        get => (IEnumerable?)GetValue(ItemsSourceProperty);
        set => SetValue(ItemsSourceProperty, value);
    }

    public object? SelectedItem
    {
        get => GetValue(SelectedItemProperty);
        set => SetValue(SelectedItemProperty, value);
    }

    public string CenterTitle
    {
        get => (string)GetValue(CenterTitleProperty);
        set => SetValue(CenterTitleProperty, value);
    }

    public string CenterSubtitle
    {
        get => (string)GetValue(CenterSubtitleProperty);
        set => SetValue(CenterSubtitleProperty, value);
    }

    public string EmptyText
    {
        get => (string)GetValue(EmptyTextProperty);
        set => SetValue(EmptyTextProperty, value);
    }

    /// <summary>가운데 구멍의 크기 비율(0 이면 일반 파이).</summary>
    public double HoleRatio
    {
        get => (double)GetValue(HoleRatioProperty);
        set => SetValue(HoleRatioProperty, value);
    }

    public Brush SeparatorBrush
    {
        get => (Brush)GetValue(SeparatorBrushProperty);
        set => SetValue(SeparatorBrushProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        double width = double.IsInfinity(availableSize.Width) ? 360 : availableSize.Width;
        double height = double.IsInfinity(availableSize.Height) ? 360 : availableSize.Height;
        return new Size(width, height);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        // 투명 배경을 깔아야 조각이 없는 영역에서도 마우스 이벤트를 받는다.
        drawingContext.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));

        RebuildItems();

        double side = Math.Min(ActualWidth, ActualHeight);
        if (side < 60)
        {
            return;
        }

        _center = new Point(ActualWidth / 2, ActualHeight / 2);
        _outerRadius = (side / 2) - PopOutDistance - 2;
        _innerRadius = _outerRadius * Math.Clamp(HoleRatio, 0, 0.9);

        double total = 0;
        foreach (IPieChartItem item in _items)
        {
            if (item.ChartValue > 0)
            {
                total += item.ChartValue;
            }
        }

        _startAngles.Clear();
        _sweepAngles.Clear();

        if (_items.Count == 0 || total <= 0)
        {
            DrawCenteredText(drawingContext, EmptyText, 13, SystemColors.GrayTextBrush, _center, ActualWidth - 20);
            return;
        }

        var separatorPen = new Pen(SeparatorBrush, 1);
        if (separatorPen.CanFreeze)
        {
            separatorPen.Freeze();
        }

        double angle = StartAngle;
        for (int i = 0; i < _items.Count; i++)
        {
            IPieChartItem item = _items[i];
            double value = item.ChartValue > 0 ? item.ChartValue : 0;
            double sweep = value / total * 360;

            _startAngles.Add(angle);
            _sweepAngles.Add(sweep);

            if (sweep > 0)
            {
                bool emphasized = i == _hoverIndex || ReferenceEquals(item, SelectedItem);
                Point center = emphasized
                    ? Offset(_center, angle + (sweep / 2), i == _hoverIndex ? PopOutDistance : PopOutDistance / 2)
                    : _center;

                Brush fill = emphasized ? Highlight(item.ChartBrush) : item.ChartBrush;
                Geometry geometry = CreateSliceGeometry(center, _outerRadius, _innerRadius, angle, sweep);
                drawingContext.DrawGeometry(fill, separatorPen, geometry);

                if (sweep >= MinLabelSweep)
                {
                    Point labelPoint = Offset(center, angle + (sweep / 2), (_outerRadius + _innerRadius) / 2);
                    string percent = (value / total * 100).ToString("F1", CultureInfo.CurrentCulture) + "%";
                    DrawCenteredText(drawingContext, percent, 11.5, Brushes.White, labelPoint, _outerRadius);
                }
            }

            angle += sweep;
        }

        DrawCenterLabels(drawingContext);
    }

    private void DrawCenterLabels(DrawingContext drawingContext)
    {
        IPieChartItem? focus = _hoverIndex >= 0 && _hoverIndex < _items.Count ? _items[_hoverIndex] : null;
        string title = focus?.ChartLabel ?? CenterTitle;
        string subtitle = focus?.ChartDetail ?? CenterSubtitle;

        if (_innerRadius < 30)
        {
            return;
        }

        double maxWidth = _innerRadius * 1.7;
        var titlePoint = new Point(_center.X, _center.Y - (string.IsNullOrEmpty(subtitle) ? 0 : 11));
        var subtitlePoint = new Point(_center.X, _center.Y + 11);

        if (!string.IsNullOrEmpty(title))
        {
            DrawCenteredText(drawingContext, title, 14, SystemColors.ControlTextBrush, titlePoint, maxWidth);
        }

        if (!string.IsNullOrEmpty(subtitle))
        {
            DrawCenteredText(drawingContext, subtitle, 12, SystemColors.GrayTextBrush, subtitlePoint, maxWidth);
        }
    }

    private void DrawCenteredText(DrawingContext drawingContext, string text, double fontSize, Brush brush, Point center, double maxWidth)
    {
        var formatted = new FormattedText(
            text,
            CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight,
            new Typeface("Segoe UI"),
            fontSize,
            brush,
            VisualTreeHelper.GetDpi(this).PixelsPerDip)
        {
            MaxTextWidth = Math.Max(20, maxWidth),
            MaxLineCount = 1,
            Trimming = TextTrimming.CharacterEllipsis,
        };

        drawingContext.DrawText(formatted, new Point(center.X - (formatted.Width / 2), center.Y - (formatted.Height / 2)));
    }

    private static Geometry CreateSliceGeometry(Point center, double outer, double inner, double startAngle, double sweep)
    {
        if (sweep >= 359.99)
        {
            var full = new EllipseGeometry(center, outer, outer);
            if (inner <= 0)
            {
                full.Freeze();
                return full;
            }

            var combined = new CombinedGeometry(GeometryCombineMode.Exclude, full, new EllipseGeometry(center, inner, inner));
            combined.Freeze();
            return combined;
        }

        var geometry = new StreamGeometry();
        using (StreamGeometryContext context = geometry.Open())
        {
            bool large = sweep > 180;
            Point outerStart = Offset(center, startAngle, outer);
            Point outerEnd = Offset(center, startAngle + sweep, outer);

            context.BeginFigure(outerStart, true, true);
            context.ArcTo(outerEnd, new Size(outer, outer), 0, large, SweepDirection.Clockwise, true, false);

            if (inner > 0)
            {
                context.LineTo(Offset(center, startAngle + sweep, inner), true, false);
                context.ArcTo(Offset(center, startAngle, inner), new Size(inner, inner), 0, large, SweepDirection.Counterclockwise, true, false);
            }
            else
            {
                context.LineTo(center, true, false);
            }
        }

        geometry.Freeze();
        return geometry;
    }

    private static Point Offset(Point center, double angleDegrees, double distance)
    {
        double radians = angleDegrees * Math.PI / 180;
        return new Point(center.X + (distance * Math.Cos(radians)), center.Y + (distance * Math.Sin(radians)));
    }

    private static Brush Highlight(Brush brush)
    {
        if (brush is not SolidColorBrush solid)
        {
            return brush;
        }

        Color color = solid.Color;
        var lighter = new SolidColorBrush(Color.FromRgb(
            (byte)(color.R + ((255 - color.R) * 0.25)),
            (byte)(color.G + ((255 - color.G) * 0.25)),
            (byte)(color.B + ((255 - color.B) * 0.25))));
        lighter.Freeze();
        return lighter;
    }

    private static void OnItemsSourceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var chart = (PieChart)d;
        chart.DetachCollection();

        if (e.NewValue is INotifyCollectionChanged observable)
        {
            chart._observable = observable;
            observable.CollectionChanged += chart.OnCollectionChanged;
        }

        chart._hoverIndex = -1;
        chart.InvalidateVisual();
    }

    private void DetachCollection()
    {
        if (_observable is not null)
        {
            _observable.CollectionChanged -= OnCollectionChanged;
            _observable = null;
        }
    }

    private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        _hoverIndex = -1;
        ToolTip = null;
        InvalidateVisual();
    }

    private void RebuildItems()
    {
        _items.Clear();
        if (ItemsSource is null)
        {
            return;
        }

        foreach (object? entry in ItemsSource)
        {
            if (entry is IPieChartItem item)
            {
                _items.Add(item);
            }
        }
    }

    private int HitTestSlice(Point point)
    {
        double dx = point.X - _center.X;
        double dy = point.Y - _center.Y;
        double distance = Math.Sqrt((dx * dx) + (dy * dy));

        if (_outerRadius <= 0 || distance > _outerRadius + PopOutDistance || distance < _innerRadius)
        {
            return -1;
        }

        double angle = Math.Atan2(dy, dx) * 180 / Math.PI;
        while (angle < StartAngle)
        {
            angle += 360;
        }

        while (angle >= StartAngle + 360)
        {
            angle -= 360;
        }

        for (int i = 0; i < _startAngles.Count; i++)
        {
            if (angle >= _startAngles[i] && angle < _startAngles[i] + _sweepAngles[i])
            {
                return _sweepAngles[i] > 0 ? i : -1;
            }
        }

        return -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);

        int index = HitTestSlice(e.GetPosition(this));
        if (index == _hoverIndex)
        {
            return;
        }

        _hoverIndex = index;
        Cursor = index >= 0 ? Cursors.Hand : Cursors.Arrow;
        ToolTip = index >= 0 ? _items[index].ChartLabel + "\n" + _items[index].ChartDetail : null;
        InvalidateVisual();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);

        if (_hoverIndex >= 0)
        {
            _hoverIndex = -1;
            ToolTip = null;
            InvalidateVisual();
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);

        int index = HitTestSlice(e.GetPosition(this));
        if (index < 0 || index >= _items.Count)
        {
            return;
        }

        IPieChartItem item = _items[index];
        SelectedItem = item;
        SliceClicked?.Invoke(this, new PieChartSliceEventArgs(item));
        e.Handled = true;
    }
}
