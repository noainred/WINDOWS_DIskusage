namespace DiskUsage.Core;

/// <summary>스캔 도중 주기적으로 전달되는 진행 상황 스냅샷.</summary>
public sealed class ScanProgress
{
    public long DirectoryCount { get; init; }
    public long FileCount { get; init; }
    public long TotalBytes { get; init; }
    public int ErrorCount { get; init; }
    public int QueuedDirectories { get; init; }
    public TimeSpan Elapsed { get; init; }
    public string? CurrentPath { get; init; }

    public double DirectoriesPerSecond =>
        Elapsed.TotalSeconds > 0 ? DirectoryCount / Elapsed.TotalSeconds : 0;
}

/// <summary>접근 거부 등으로 읽지 못한 경로.</summary>
public sealed record ScanError(string Path, int ErrorCode, string Message);

/// <summary>가장 큰 파일 목록 항목.</summary>
public sealed record FileEntry(string Path, long Size);

/// <summary>확장자(파일 형식) 하나의 합계.</summary>
public sealed record ExtensionStat(string Extension, long Size, long Count);

public sealed class ScanResult
{
    public required DirectoryNode Root { get; init; }
    public required string RootPath { get; init; }
    public required TimeSpan Duration { get; init; }
    public required bool Canceled { get; init; }
    public required long DirectoryCount { get; init; }
    public required long FileCount { get; init; }
    public required int ThreadCount { get; init; }
    public required IReadOnlyList<FileEntry> TopFiles { get; init; }
    public required IReadOnlyList<ScanError> Errors { get; init; }
    public required int ErrorCount { get; init; }

    /// <summary>확장자별 합계(크기 내림차순). ScanOptions.CollectExtensionStats 가 꺼져 있으면 비어 있다.</summary>
    public IReadOnlyList<ExtensionStat> ExtensionStats { get; init; } = Array.Empty<ExtensionStat>();

    public long TotalSize => Root.TotalSize;

    /// <summary>크기 기준 상위 폴더 목록.</summary>
    public IReadOnlyList<DirectoryNode> GetTopDirectories(int count)
    {
        if (count <= 0)
        {
            return Array.Empty<DirectoryNode>();
        }

        var all = new List<DirectoryNode>();
        foreach (DirectoryNode node in Root.EnumerateDescendants())
        {
            all.Add(node);
        }

        all.Sort(static (a, b) => b.TotalSize.CompareTo(a.TotalSize));
        return all.Count > count ? all.GetRange(0, count) : all;
    }
}
