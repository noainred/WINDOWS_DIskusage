using DiskUsage.Core;

namespace DiskUsage.App.ViewModels;

/// <summary>"큰 폴더 순위" 목록의 한 행.</summary>
public sealed class FolderRowViewModel
{
    public FolderRowViewModel(int rank, DirectoryNode node, long rootSize)
    {
        Rank = rank;
        Node = node;
        FullPath = node.FullPath;
        SizeText = SizeFormatter.Format(node.TotalSize);
        TotalSize = node.TotalSize;
        FileCountText = SizeFormatter.FormatCount(node.TotalFileCount);
        Percent = rootSize > 0 ? node.TotalSize * 100.0 / rootSize : 0;
        PercentText = Percent.ToString("F2") + "%";
    }

    public int Rank { get; }
    public DirectoryNode Node { get; }
    public string FullPath { get; }
    public string SizeText { get; }
    public long TotalSize { get; }
    public string FileCountText { get; }
    public double Percent { get; }
    public string PercentText { get; }
}

/// <summary>"큰 파일 순위" 목록의 한 행.</summary>
public sealed class FileRowViewModel
{
    public FileRowViewModel(int rank, FileEntry entry)
    {
        Rank = rank;
        FullPath = entry.Path;
        SizeText = SizeFormatter.Format(entry.Size);
        Size = entry.Size;
    }

    public int Rank { get; }
    public string FullPath { get; }
    public string SizeText { get; }
    public long Size { get; }
}

/// <summary>읽지 못한 경로 목록의 한 행.</summary>
public sealed class ErrorRowViewModel
{
    public ErrorRowViewModel(ScanError error)
    {
        FullPath = error.Path;
        Message = error.Message.Trim();
        ErrorCode = error.ErrorCode;
    }

    public string FullPath { get; }
    public string Message { get; }
    public int ErrorCode { get; }
}
