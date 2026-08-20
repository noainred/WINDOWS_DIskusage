using System.Windows.Media;

namespace DiskUsage.App.Controls;

/// <summary><see cref="PieChart"/> 가 한 조각을 그리는 데 필요한 최소한의 정보.</summary>
public interface IPieChartItem
{
    /// <summary>조각의 크기(합계 대비 비율로 환산된다).</summary>
    double ChartValue { get; }

    Brush ChartBrush { get; }

    /// <summary>가운데와 툴팁에 표시할 이름.</summary>
    string ChartLabel { get; }

    /// <summary>툴팁 둘째 줄(크기·비율 등).</summary>
    string ChartDetail { get; }
}
