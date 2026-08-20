using DiskUsage.Core;
using Xunit;

namespace DiskUsage.Tests;

public class ExtensionStatsTests
{
    [Theory]
    [InlineData("movie.mp4", ".mp4")]
    [InlineData("archive.tar.gz", ".gz")]
    [InlineData("noextension", "")]
    [InlineData(".gitignore", "")]
    [InlineData("trailingdot.", "")]
    [InlineData("weird.thisistoolongforanextension", "")]
    public void GetExtension_ExtractsTail(string fileName, string expected)
    {
        Assert.Equal(expected, ExtensionAccumulator.GetExtension(fileName).ToString());
    }

    [Fact]
    public void Accumulator_MergesCaseInsensitively()
    {
        var first = new ExtensionAccumulator();
        first.AddFile("a.TXT", 100);
        first.AddFile("b.txt", 50);
        first.AddFile("c.bin", 500);

        var second = new ExtensionAccumulator();
        second.AddFile("d.Txt", 25);
        second.AddFile("noext", 7);

        IReadOnlyList<ExtensionStat> merged = ExtensionAccumulator.Merge(new[] { first, second });

        Assert.Equal(3, merged.Count);
        Assert.Equal(".bin", merged[0].Extension);
        Assert.Equal(500, merged[0].Size);

        ExtensionStat text = merged.Single(stat => stat.Extension == ".txt");
        Assert.Equal(175, text.Size);
        Assert.Equal(3, text.Count);

        ExtensionStat none = merged.Single(stat => stat.Extension.Length == 0);
        Assert.Equal(7, none.Size);
    }

    [Fact]
    public void Scan_CollectsExtensionTotals()
    {
        using var temp = new TempDirectory();
        temp.CreateFile("a.bin", 1000);
        temp.CreateFile(@"sub\b.BIN", 2000);
        temp.CreateFile(@"sub\c.txt", 300);
        temp.CreateFile("readme", 7);

        ScanResult result = new DiskScanner(new ScanOptions { ThreadCount = 8 }).Scan(temp.Path);

        Assert.Equal(3, result.ExtensionStats.Count);
        Assert.Equal(".bin", result.ExtensionStats[0].Extension);
        Assert.Equal(3000, result.ExtensionStats[0].Size);
        Assert.Equal(2, result.ExtensionStats[0].Count);

        long total = 0;
        foreach (ExtensionStat stat in result.ExtensionStats)
        {
            total += stat.Size;
        }

        Assert.Equal(result.TotalSize, total);
    }

    [Fact]
    public void Scan_SkipsExtensionStatsWhenDisabled()
    {
        using var temp = new TempDirectory();
        temp.CreateFile("a.bin", 10);

        var options = new ScanOptions { ThreadCount = 2, CollectExtensionStats = false };
        ScanResult result = new DiskScanner(options).Scan(temp.Path);

        Assert.Empty(result.ExtensionStats);
    }
}
