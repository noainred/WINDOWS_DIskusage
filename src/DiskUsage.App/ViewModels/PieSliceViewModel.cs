using System.Windows.Media;
using DiskUsage.App.Controls;
using DiskUsage.Core;

namespace DiskUsage.App.ViewModels;

/// <summary>파이 차트와 범례 목록이 함께 쓰는 조각 하나.</summary>
public sealed class PieSliceViewModel : IPieChartItem
{
    public PieSliceViewModel(PieSlice slice, int colorIndex)
    {
        Slice = slice;
        Fill = ChartPalette.GetBrush(slice.Kind, colorIndex);
        SizeText = SizeFormatter.Format(slice.Size);
        PercentText = slice.Percent.ToString("F1") + "%";
        FileCountText = SizeFormatter.FormatCount(slice.FileCount);
    }

    public PieSlice Slice { get; }

    public string Label => Slice.Label;

    public string? FullPath => Slice.FullPath;

    public DirectoryNode? Node => Slice.Node;

    public long Size => Slice.Size;

    public double Percent => Slice.Percent;

    public string SizeText { get; }

    public string PercentText { get; }

    public string FileCountText { get; }

    public Brush Fill { get; }

    public bool CanDrillDown => Slice.CanDrillDown;

    /// <summary>더 들어갈 수 있는 조각임을 목록에서 알려 주는 표시.</summary>
    public string DrillHint => CanDrillDown ? "▸" : string.Empty;

    double IPieChartItem.ChartValue => Slice.Size;

    Brush IPieChartItem.ChartBrush => Fill;

    string IPieChartItem.ChartLabel => Label;

    string IPieChartItem.ChartDetail => $"{SizeText} · {PercentText}" +
        (Slice.FileCount > 0 ? $" · 파일 {FileCountText}개" : string.Empty);
}

/// <summary>파이 차트 위쪽 경로 이동 단추 하나.</summary>
public sealed class ChartCrumbViewModel
{
    public ChartCrumbViewModel(DirectoryNode node, bool isCurrent)
    {
        Node = node;
        Name = node.Name;
        IsCurrent = isCurrent;
    }

    public DirectoryNode Node { get; }

    public string Name { get; }

    public bool IsCurrent { get; }
}
