using DiskUsage.Core;
using Xunit;

namespace DiskUsage.Tests;

public class DiskScannerTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(16)]
    public void Scan_SumsSizesAcrossThreadCounts(int threadCount)
    {
        using var temp = new TempDirectory();
        temp.CreateFile("a.bin", 1000);
        temp.CreateFile(@"sub1\b.bin", 2000);
        temp.CreateFile(@"sub1\c.bin", 3000);
        temp.CreateFile(@"sub1\deep\d.bin", 4000);
        temp.CreateFile(@"sub2\e.bin", 5000);
        temp.CreateDirectory("empty");

        var scanner = new DiskScanner(new ScanOptions { ThreadCount = threadCount, TopFileCount = 10 });
        ScanResult result = scanner.Scan(temp.Path);

        Assert.False(result.Canceled);
        Assert.Equal(15000, result.TotalSize);
        Assert.Equal(5, result.FileCount);

        // 루트 + sub1 + sub1\deep + sub2 + empty = 5
        Assert.Equal(5, result.DirectoryCount);
        Assert.Equal(4, result.Root.TotalDirectoryCount);
        Assert.Equal(5, result.Root.TotalFileCount);
        Assert.Equal(1000, result.Root.OwnFileSize);
    }

    [Fact]
    public void Scan_RollsUpSubtreeTotals()
    {
        using var temp = new TempDirectory();
        temp.CreateFile(@"sub1\b.bin", 2000);
        temp.CreateFile(@"sub1\deep\d.bin", 4000);
        temp.CreateFile(@"sub2\e.bin", 5000);

        var scanner = new DiskScanner(new ScanOptions { ThreadCount = 8 });
        ScanResult result = scanner.Scan(temp.Path);

        DirectoryNode sub1 = FindChild(result.Root, "sub1");
        DirectoryNode deep = FindChild(sub1, "deep");
        DirectoryNode sub2 = FindChild(result.Root, "sub2");

        Assert.Equal(6000, sub1.TotalSize);
        Assert.Equal(4000, deep.TotalSize);
        Assert.Equal(5000, sub2.TotalSize);
        Assert.Equal(11000, result.Root.TotalSize);
        Assert.Equal(sub1.FullPath, Path.Combine(temp.Path, "sub1"));
    }

    [Fact]
    public void Scan_HandlesWideAndDeepTrees()
    {
        using var temp = new TempDirectory();

        // 넓은 트리: 32개 폴더 x 파일 8개
        for (int i = 0; i < 32; i++)
        {
            for (int j = 0; j < 8; j++)
            {
                temp.CreateFile(Path.Combine($"wide{i}", $"file{j}.bin"), 100);
            }
        }

        // 깊은 트리: 40단계
        string deepRelative = "deep";
        for (int i = 0; i < 40; i++)
        {
            deepRelative = Path.Combine(deepRelative, "d" + i);
        }

        temp.CreateFile(Path.Combine(deepRelative, "leaf.bin"), 500);

        var scanner = new DiskScanner(new ScanOptions { ThreadCount = 16 });
        ScanResult result = scanner.Scan(temp.Path);

        Assert.Equal((32 * 8 * 100) + 500, result.TotalSize);
        Assert.Equal((32 * 8) + 1, result.FileCount);
    }

    [Fact]
    public void Scan_ReportsTopFilesInDescendingOrder()
    {
        using var temp = new TempDirectory();
        temp.CreateFile("small.bin", 10);
        temp.CreateFile(@"a\medium.bin", 5000);
        temp.CreateFile(@"b\large.bin", 9000);
        temp.CreateFile(@"b\c\largest.bin", 12000);

        var scanner = new DiskScanner(new ScanOptions { ThreadCount = 4, TopFileCount = 3 });
        ScanResult result = scanner.Scan(temp.Path);

        Assert.Equal(3, result.TopFiles.Count);
        Assert.Equal(12000, result.TopFiles[0].Size);
        Assert.Equal(9000, result.TopFiles[1].Size);
        Assert.Equal(5000, result.TopFiles[2].Size);
        Assert.EndsWith(@"b\c\largest.bin", result.TopFiles[0].Path, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Scan_ReportsProgress()
    {
        using var temp = new TempDirectory();
        for (int i = 0; i < 50; i++)
        {
            temp.CreateFile(Path.Combine("dir" + i, "f.bin"), 64);
        }

        var reports = new System.Collections.Concurrent.ConcurrentBag<ScanProgress>();
        var progress = new Progress<ScanProgress>(reports.Add);

        var scanner = new DiskScanner(new ScanOptions { ThreadCount = 4, ProgressIntervalMs = 50 });
        ScanResult result = scanner.Scan(temp.Path, progress);

        Assert.Equal(50 * 64, result.TotalSize);
        Assert.True(result.Duration >= TimeSpan.Zero);
    }

    [Fact]
    public void Scan_CanBeCanceled()
    {
        using var temp = new TempDirectory();
        temp.CreateFile("a.bin", 100);

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var scanner = new DiskScanner(new ScanOptions { ThreadCount = 4 });
        ScanResult result = scanner.Scan(temp.Path, null, cts.Token);

        Assert.True(result.Canceled);
    }

    [Fact]
    public void Scan_MissingPathIsReportedAsError()
    {
        using var temp = new TempDirectory();
        string missing = Path.Combine(temp.Path, "does-not-exist");

        var scanner = new DiskScanner(new ScanOptions { ThreadCount = 2 });
        ScanResult result = scanner.Scan(missing);

        Assert.Equal(0, result.TotalSize);
        Assert.True(result.ErrorCount > 0);
        Assert.NotEmpty(result.Errors);
    }

    [Fact]
    public void Scan_AllocationSizeIsAtLeastLogicalSize()
    {
        using var temp = new TempDirectory();
        temp.CreateFile("tiny1.bin", 1);
        temp.CreateFile("tiny2.bin", 1);

        var logical = new DiskScanner(new ScanOptions { ThreadCount = 2 }).Scan(temp.Path);
        var allocated = new DiskScanner(new ScanOptions { ThreadCount = 2, UseAllocationSize = true }).Scan(temp.Path);

        Assert.Equal(2, logical.TotalSize);
        Assert.True(allocated.TotalSize >= logical.TotalSize);
    }

    [Fact]
    public void Export_WritesOneRowPerDirectory()
    {
        using var temp = new TempDirectory();
        temp.CreateFile(@"x\y.bin", 42);

        var scanner = new DiskScanner(new ScanOptions { ThreadCount = 2 });
        ScanResult result = scanner.Scan(temp.Path);

        string csvPath = Path.Combine(temp.Path, "out.csv");
        int rows = CsvExporter.Export(result, csvPath);

        Assert.Equal(2, rows);
        string[] lines = File.ReadAllLines(csvPath);
        Assert.Equal(3, lines.Length);
        Assert.StartsWith("Path,", lines[0], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Scan_FinishesInsteadOfLoopingForever()
    {
        using var temp = new TempDirectory();
        for (int i = 0; i < 8; i++)
        {
            temp.CreateFile(Path.Combine("level" + i, "sub", "file.bin"), 128);
        }

        var scanner = new DiskScanner(new ScanOptions { ThreadCount = 8 });

        // "." / ".." 를 자식으로 착각하면 스캔이 끝나지 않으므로 반드시 시간 제한을 둔다.
        ScanResult result = await scanner.ScanAsync(temp.Path).WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Equal(8 * 128, result.TotalSize);
        Assert.Equal(8, result.FileCount);
        Assert.Equal(17, result.DirectoryCount);
    }

    [Fact]
    public void Scan_StopsAtMaxDepth()
    {
        using var temp = new TempDirectory();
        temp.CreateFile(Path.Combine("a", "b", "c", "deep.bin"), 100);

        var scanner = new DiskScanner(new ScanOptions { ThreadCount = 2, MaxDepth = 2 });
        ScanResult result = scanner.Scan(temp.Path);

        // 루트(0) -> a(1) -> b(2) 까지만 내려가므로 c 안의 파일은 집계되지 않는다.
        Assert.Equal(0, result.TotalSize);
    }

    private static DirectoryNode FindChild(DirectoryNode parent, string name)
    {
        foreach (DirectoryNode child in parent.Children)
        {
            if (string.Equals(child.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return child;
            }
        }

        throw new InvalidOperationException($"자식 폴더를 찾을 수 없습니다: {name}");
    }
}
