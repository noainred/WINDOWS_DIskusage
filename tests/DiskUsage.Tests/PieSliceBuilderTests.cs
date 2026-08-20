using DiskUsage.Core;
using Xunit;

namespace DiskUsage.Tests;

public class PieSliceBuilderTests
{
    [Fact]
    public void BuildFolderSlices_SplitsSubfoldersAndOwnFiles()
    {
        using var temp = new TempDirectory();
        temp.CreateFile("root.bin", 1000);
        temp.CreateFile(@"big\a.bin", 6000);
        temp.CreateFile(@"small\b.bin", 3000);

        ScanResult result = new DiskScanner(new ScanOptions { ThreadCount = 4 }).Scan(temp.Path);
        IReadOnlyList<PieSlice> slices = PieSliceBuilder.BuildFolderSlices(result.Root);

        Assert.Equal(3, slices.Count);

        // 큰 것부터 정렬된다.
        Assert.Equal("big", slices[0].Label);
        Assert.Equal(6000, slices[0].Size);
        Assert.Equal(PieSliceKind.Folder, slices[0].Kind);
        Assert.True(slices[0].CanDrillDown);

        Assert.Equal("small", slices[1].Label);
        Assert.Equal(PieSliceKind.OwnFiles, slices[2].Kind);
        Assert.Equal(1000, slices[2].Size);
        Assert.False(slices[2].CanDrillDown);

        // 비율 합은 100%.
        double sum = 0;
        foreach (PieSlice slice in slices)
        {
            sum += slice.Percent;
        }

        Assert.Equal(100.0, sum, 3);
        Assert.Equal(60.0, slices[0].Percent, 3);
    }

    [Fact]
    public void BuildFolderSlices_GroupsSmallEntriesIntoOthers()
    {
        using var temp = new TempDirectory();
        temp.CreateFile(@"big\a.bin", 1_000_000);
        for (int i = 0; i < 20; i++)
        {
            temp.CreateFile($@"tiny{i}\b.bin", 100);
        }

        ScanResult result = new DiskScanner(new ScanOptions { ThreadCount = 4 }).Scan(temp.Path);
        IReadOnlyList<PieSlice> slices = PieSliceBuilder.BuildFolderSlices(result.Root, maxSlices: 6);

        Assert.InRange(slices.Count, 2, 6);

        PieSlice others = slices[slices.Count - 1];
        Assert.Equal(PieSliceKind.Others, others.Kind);
        Assert.False(others.CanDrillDown);
        Assert.True(others.GroupedCount > 1);

        long total = 0;
        foreach (PieSlice slice in slices)
        {
            total += slice.Size;
        }

        // 묶은 뒤에도 합계는 폴더 전체 크기와 같아야 한다.
        Assert.Equal(result.Root.TotalSize, total);
    }

    [Fact]
    public void BuildFolderSlices_ReturnsEmptyForEmptyFolder()
    {
        using var temp = new TempDirectory();
        temp.CreateDirectory("empty");

        ScanResult result = new DiskScanner(new ScanOptions { ThreadCount = 2 }).Scan(temp.Path);

        Assert.Empty(PieSliceBuilder.BuildFolderSlices(result.Root));
    }

    [Fact]
    public void BuildFileTypeSlices_SortsAndGroups()
    {
        var stats = new List<ExtensionStat>
        {
            new(".mp4", 800, 2),
            new(".txt", 150, 3),
            new(".log", 40, 4),
            new(".tmp", 10, 5),
        };

        IReadOnlyList<PieSlice> slices = PieSliceBuilder.BuildFileTypeSlices(stats, maxSlices: 3);

        Assert.Equal(3, slices.Count);
        Assert.Equal(".mp4", slices[0].Label);
        Assert.Equal(80.0, slices[0].Percent, 3);
        Assert.Equal(PieSliceKind.FileType, slices[1].Kind);
        Assert.Equal(PieSliceKind.Others, slices[2].Kind);
        Assert.Equal(50, slices[2].Size);
        Assert.Equal(2, slices[2].GroupedCount);
        Assert.Equal(9, slices[2].FileCount);
    }

    [Fact]
    public void BuildFileTypeSlices_ReturnsEmptyWhenNoData()
    {
        Assert.Empty(PieSliceBuilder.BuildFileTypeSlices(Array.Empty<ExtensionStat>()));
    }
}
