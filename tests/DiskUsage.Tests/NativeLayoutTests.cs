using System.Runtime.InteropServices;
using DiskUsage.Core;
using Xunit;

namespace DiskUsage.Tests;

/// <summary>
/// WIN32_FIND_DATAW 레이아웃 검증.
/// 필드 오프셋이 하나라도 어긋나면 파일 크기와 이름을 엉뚱한 위치에서 읽게 되고,
/// "." / ".." 판정이 깨져 같은 폴더를 무한히 반복하게 된다.
/// </summary>
public class NativeLayoutTests
{
    [Fact]
    public void Win32FindData_MatchesNativeLayout()
    {
        Assert.Equal(592, Marshal.SizeOf<NativeMethods.Win32FindData>());

        Assert.Equal(0, Marshal.OffsetOf<NativeMethods.Win32FindData>("dwFileAttributes").ToInt32());
        Assert.Equal(4, Marshal.OffsetOf<NativeMethods.Win32FindData>("ftCreationTimeLow").ToInt32());
        Assert.Equal(12, Marshal.OffsetOf<NativeMethods.Win32FindData>("ftLastAccessTimeLow").ToInt32());
        Assert.Equal(20, Marshal.OffsetOf<NativeMethods.Win32FindData>("ftLastWriteTimeLow").ToInt32());
        Assert.Equal(28, Marshal.OffsetOf<NativeMethods.Win32FindData>("nFileSizeHigh").ToInt32());
        Assert.Equal(32, Marshal.OffsetOf<NativeMethods.Win32FindData>("nFileSizeLow").ToInt32());
        Assert.Equal(36, Marshal.OffsetOf<NativeMethods.Win32FindData>("dwReserved0").ToInt32());
        Assert.Equal(40, Marshal.OffsetOf<NativeMethods.Win32FindData>("dwReserved1").ToInt32());
        Assert.Equal(44, Marshal.OffsetOf<NativeMethods.Win32FindData>("cFileName").ToInt32());
        Assert.Equal(564, Marshal.OffsetOf<NativeMethods.Win32FindData>("cAlternateFileName").ToInt32());
    }
}
