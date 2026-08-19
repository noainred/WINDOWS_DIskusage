namespace DiskUsage.Core;

/// <summary>
/// 스캔 결과를 파이 차트용 조각 목록으로 바꾼다.
/// 큰 것부터 정렬하고, 화면에서 알아볼 수 없을 만큼 작은 조각은 "기타"로 묶는다.
/// </summary>
public static class PieSliceBuilder
{
    public const int DefaultMaxSlices = 12;

    public const int MinSlices = 2;

    public const int MaxSlices = 64;

    /// <summary>이 비율보다 작은 조각은 개수와 상관없이 "기타"로 묶는다(%).</summary>
    public const double MinVisiblePercent = 0.35;

    /// <summary>
    /// 폴더 하나의 구성(하위 폴더 + 이 폴더의 파일)을 조각으로 만든다.
    /// </summary>
    public static IReadOnlyList<PieSlice> BuildFolderSlices(DirectoryNode node, int maxSlices = DefaultMaxSlices)
    {
        ArgumentNullException.ThrowIfNull(node);

        long total = node.TotalSize;
        if (total <= 0)
        {
            return Array.Empty<PieSlice>();
        }

        var candidates = new List<PieSlice>(node.Children.Count + 1);

        foreach (DirectoryNode child in node.Children)
        {
            long size = child.TotalSize;
            if (size <= 0)
            {
                continue;
            }

            candidates.Add(new PieSlice
            {
                Label = child.Name,
                Size = size,
                Percent = Ratio(size, total),
                Kind = PieSliceKind.Folder,
                Node = child,
                FullPath = child.FullPath,
                FileCount = child.TotalFileCount,
            });
        }

        if (node.OwnFileSize > 0)
        {
            candidates.Add(new PieSlice
            {
                Label = "(이 폴더의 파일)",
                Size = node.OwnFileSize,
                Percent = Ratio(node.OwnFileSize, total),
                Kind = PieSliceKind.OwnFiles,
                FullPath = node.FullPath,
                FileCount = node.OwnFileCount,
            });
        }

        return Reduce(candidates, total, maxSlices);
    }

    /// <summary>확장자별 합계를 조각으로 만든다.</summary>
    public static IReadOnlyList<PieSlice> BuildFileTypeSlices(
        IReadOnlyList<ExtensionStat> stats,
        int maxSlices = DefaultMaxSlices)
    {
        ArgumentNullException.ThrowIfNull(stats);

        long total = 0;
        foreach (ExtensionStat stat in stats)
        {
            total += stat.Size;
        }

        if (total <= 0)
        {
            return Array.Empty<PieSlice>();
        }

        var candidates = new List<PieSlice>(stats.Count);
        foreach (ExtensionStat stat in stats)
        {
            if (stat.Size <= 0)
            {
                continue;
            }

            candidates.Add(new PieSlice
            {
                Label = stat.Extension.Length == 0 ? "(확장자 없음)" : stat.Extension,
                Size = stat.Size,
                Percent = Ratio(stat.Size, total),
                Kind = PieSliceKind.FileType,
                FileCount = stat.Count,
            });
        }

        return Reduce(candidates, total, maxSlices);
    }

    private static IReadOnlyList<PieSlice> Reduce(List<PieSlice> candidates, long total, int maxSlices)
    {
        if (candidates.Count == 0)
        {
            return Array.Empty<PieSlice>();
        }

        maxSlices = Math.Clamp(maxSlices, MinSlices, MaxSlices);
        candidates.Sort(static (a, b) => b.Size.CompareTo(a.Size));

        // 자리 하나는 "기타"를 위해 남겨 둔다. 묶을 것이 없으면 그대로 다 보여준다.
        int keep = candidates.Count <= maxSlices ? candidates.Count : maxSlices - 1;
        while (keep > 1 && candidates[keep - 1].Percent < MinVisiblePercent)
        {
            keep--;
        }

        if (keep >= candidates.Count)
        {
            return candidates;
        }

        long othersSize = 0;
        long othersFiles = 0;
        for (int i = keep; i < candidates.Count; i++)
        {
            othersSize += candidates[i].Size;
            othersFiles += candidates[i].FileCount;
        }

        int groupedCount = candidates.Count - keep;
        var result = new List<PieSlice>(keep + 1);
        result.AddRange(candidates.GetRange(0, keep));
        result.Add(new PieSlice
        {
            Label = $"기타 {groupedCount:N0}개",
            Size = othersSize,
            Percent = Ratio(othersSize, total),
            Kind = PieSliceKind.Others,
            FileCount = othersFiles,
            GroupedCount = groupedCount,
        });

        return result;
    }

    private static double Ratio(long size, long total) => total > 0 ? size * 100.0 / total : 0;
}
