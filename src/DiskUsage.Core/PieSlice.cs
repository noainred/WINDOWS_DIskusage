namespace DiskUsage.Core;

/// <summary>파이 차트 한 조각이 무엇을 나타내는지.</summary>
public enum PieSliceKind
{
    /// <summary>하위 폴더 하나.</summary>
    Folder,

    /// <summary>현재 폴더에 직접 들어 있는 파일들의 합계.</summary>
    OwnFiles,

    /// <summary>작아서 하나로 묶은 나머지 항목들.</summary>
    Others,

    /// <summary>확장자(파일 형식) 하나.</summary>
    FileType,
}

/// <summary>파이 차트 한 조각. UI 프레임워크에 의존하지 않아 단위 테스트로 검증할 수 있다.</summary>
public sealed class PieSlice
{
    public required string Label { get; init; }

    public required long Size { get; init; }

    /// <summary>전체(=차트의 합) 대비 비율(%).</summary>
    public required double Percent { get; init; }

    public required PieSliceKind Kind { get; init; }

    /// <summary>폴더 조각이면 해당 노드. 그 외에는 null.</summary>
    public DirectoryNode? Node { get; init; }

    public string? FullPath { get; init; }

    public long FileCount { get; init; }

    /// <summary>"기타" 조각에 묶인 항목 수. 다른 조각에서는 0.</summary>
    public int GroupedCount { get; init; }

    /// <summary>이 조각을 눌러 더 안쪽으로 들어갈 수 있는지.</summary>
    public bool CanDrillDown => Kind == PieSliceKind.Folder && Node is not null && Node.TotalSize > 0;

    public override string ToString() => $"{Label} {SizeFormatter.Format(Size)} ({Percent:F1}%)";
}
