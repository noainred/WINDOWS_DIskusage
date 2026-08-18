using System.Globalization;
using DiskUsage.Core;
using Xunit;

namespace DiskUsage.Tests;

public class HelperTests
{
    public HelperTests()
    {
        // 크기 문자열은 현재 문화권의 소수 구분자를 쓰므로 테스트에서는 고정한다.
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
    }

    [Theory]
    [InlineData(0, "0 B")]
    [InlineData(512, "512 B")]
    [InlineData(1024, "1.00 KB")]
    [InlineData(1536, "1.50 KB")]
    [InlineData(1048576, "1.00 MB")]
    [InlineData(1073741824, "1.00 GB")]
    public void Format_ProducesReadableSizes(long bytes, string expected)
    {
        Assert.Equal(expected, SizeFormatter.Format(bytes));
    }

    [Theory]
    [InlineData(@"C:\Windows", @"\\?\C:\Windows")]
    [InlineData(@"\\server\share\dir", @"\\?\UNC\server\share\dir")]
    [InlineData(@"\\?\C:\Already", @"\\?\C:\Already")]
    public void ToExtendedPath_AddsPrefix(string input, string expected)
    {
        Assert.Equal(expected, PathUtil.ToExtendedPath(input));
    }

    [Theory]
    [InlineData(@"C:\Windows", @"\\?\C:\Windows\*")]
    [InlineData(@"C:\", @"\\?\C:\*")]
    public void ToSearchPattern_AppendsWildcard(string input, string expected)
    {
        Assert.Equal(expected, PathUtil.ToSearchPattern(input));
    }

    [Fact]
    public void NormalizeRoot_KeepsDriveRootSeparator()
    {
        Assert.Equal(@"C:\", PathUtil.NormalizeRoot("C:"));
        Assert.Equal(@"C:\", PathUtil.NormalizeRoot(@"C:\"));
        Assert.Equal(@"C:\Windows", PathUtil.NormalizeRoot(@"C:\Windows\"));
    }

    [Fact]
    public void NormalizeRoot_RejectsEmptyPath()
    {
        Assert.Throws<ArgumentException>(() => PathUtil.NormalizeRoot("   "));
    }

    [Fact]
    public void ThreadCount_IsClamped()
    {
        var options = new ScanOptions { ThreadCount = 0 };
        Assert.Equal(1, options.ThreadCount);

        options.ThreadCount = 5000;
        Assert.Equal(128, options.ThreadCount);
    }
}
