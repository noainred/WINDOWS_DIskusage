using System.Runtime.InteropServices;

namespace DiskUsage.Core;

/// <summary>
/// FindFirstFileEx 기반 디렉터리 열거용 P/Invoke 선언.
/// .NET의 Directory.EnumerateFileSystemEntries 는 항목마다 FileSystemInfo 를 만들지만,
/// 여기서는 WIN32_FIND_DATA 에 이미 들어 있는 크기/속성을 그대로 사용해 추가 stat 호출을 없앤다.
/// </summary>
internal static class NativeMethods
{
    internal const int MaxPath = 260;

    internal const uint FileAttributeDirectory = 0x00000010;
    internal const uint FileAttributeReparsePoint = 0x00000400;
    internal const uint FileAttributeHidden = 0x00000002;
    internal const uint FileAttributeSystem = 0x00000004;

    /// <summary>cAlternateFileName(8.3 이름) 조회를 생략해 열거 속도를 높인다.</summary>
    internal const int FindExInfoBasic = 1;
    internal const int FindExSearchNameMatch = 0;

    /// <summary>커널이 한 번에 더 많은 디렉터리 항목을 가져오게 한다.</summary>
    internal const int FindFirstExLargeFetch = 0x00000002;

    internal const int ErrorFileNotFound = 2;
    internal const int ErrorPathNotFound = 3;
    internal const int ErrorAccessDenied = 5;
    internal const int ErrorNoMoreFiles = 18;

    internal static readonly IntPtr InvalidHandleValue = new(-1);

    /// <summary>
    /// WIN32_FIND_DATAW 와 바이트 단위로 같은 레이아웃이어야 한다.
    /// FILETIME 은 DWORD 두 개(4바이트 정렬)이므로 long 으로 선언하면
    /// x64에서 8바이트 정렬 패딩이 끼어 이후 필드가 전부 밀린다.
    /// 그래서 모든 필드를 uint 로 두어 네이티브 구조체(총 592바이트)와 정확히 맞춘다.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal unsafe struct Win32FindData
    {
        public uint dwFileAttributes;
        public uint ftCreationTimeLow;
        public uint ftCreationTimeHigh;
        public uint ftLastAccessTimeLow;
        public uint ftLastAccessTimeHigh;
        public uint ftLastWriteTimeLow;
        public uint ftLastWriteTimeHigh;
        public uint nFileSizeHigh;
        public uint nFileSizeLow;
        public uint dwReserved0;
        public uint dwReserved1;
        public fixed char cFileName[MaxPath];
        public fixed char cAlternateFileName[14];
    }

    [DllImport("kernel32.dll", EntryPoint = "FindFirstFileExW", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern IntPtr FindFirstFileEx(
        string lpFileName,
        int fInfoLevelId,
        out Win32FindData lpFindFileData,
        int fSearchOp,
        IntPtr lpSearchFilter,
        int dwAdditionalFlags);

    [DllImport("kernel32.dll", EntryPoint = "FindNextFileW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool FindNextFile(IntPtr hFindFile, out Win32FindData lpFindFileData);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool FindClose(IntPtr hFindFile);

    [DllImport("kernel32.dll", EntryPoint = "GetDiskFreeSpaceW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetDiskFreeSpace(
        string lpRootPathName,
        out uint lpSectorsPerCluster,
        out uint lpBytesPerSector,
        out uint lpNumberOfFreeClusters,
        out uint lpTotalNumberOfClusters);
}
