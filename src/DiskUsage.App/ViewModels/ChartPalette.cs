using System.Windows.Media;
using DiskUsage.Core;

namespace DiskUsage.App.ViewModels;

/// <summary>파이 차트 조각 색상. 인접한 조각이 헷갈리지 않도록 색상환에서 떨어진 색을 번갈아 쓴다.</summary>
public static class ChartPalette
{
    private static readonly SolidColorBrush[] Brushes = Create(
        "#4E79A7", "#F28E2B", "#59A14F", "#E15759", "#76B7B2", "#EDC948",
        "#B07AA1", "#FF9DA7", "#9C755F", "#86BCB6", "#D37295", "#8CD17D",
        "#499894", "#F1CE63", "#A0CBE8", "#FFBE7D", "#D4A6C8", "#79706E");

    /// <summary>"기타"로 묶인 조각.</summary>
    public static SolidColorBrush OthersBrush { get; } = Frozen("#BFC4C9");

    /// <summary>현재 폴더에 직접 들어 있는 파일들.</summary>
    public static SolidColorBrush OwnFilesBrush { get; } = Frozen("#6B7A8F");

    public static SolidColorBrush GetBrush(PieSliceKind kind, int index) => kind switch
    {
        PieSliceKind.Others => OthersBrush,
        PieSliceKind.OwnFiles => OwnFilesBrush,
        _ => Brushes[((index % Brushes.Length) + Brushes.Length) % Brushes.Length],
    };

    private static SolidColorBrush[] Create(params string[] colors)
    {
        var result = new SolidColorBrush[colors.Length];
        for (int i = 0; i < colors.Length; i++)
        {
            result[i] = Frozen(colors[i]);
        }

        return result;
    }

    private static SolidColorBrush Frozen(string color)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        brush.Freeze();
        return brush;
    }
}
