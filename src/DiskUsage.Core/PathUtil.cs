namespace DiskUsage.Core;

public static class PathUtil
{
    private const string ExtendedPrefix = @"\\?\";
    private const string ExtendedUncPrefix = @"\\?\UNC\";

    /// <summary>
    /// MAX_PATH(260자) 제한을 넘는 경로도 열거할 수 있도록 확장 길이 접두사를 붙인다.
    /// </summary>
    public static string ToExtendedPath(string path)
    {
        if (path.StartsWith(ExtendedPrefix, StringComparison.Ordinal))
        {
            return path;
        }

        // UNC: \\server\share -> \\?\UNC\server\share
        if (path.StartsWith(@"\\", StringComparison.Ordinal))
        {
            return ExtendedUncPrefix + path.Substring(2);
        }

        return ExtendedPrefix + path;
    }

    /// <summary>디렉터리 경로 뒤에 검색 패턴(\*)을 붙인다.</summary>
    public static string ToSearchPattern(string directoryPath)
    {
        string extended = ToExtendedPath(directoryPath);
        return extended.EndsWith('\\') ? extended + "*" : extended + @"\*";
    }

    /// <summary>사용자가 입력한 경로를 스캔 루트로 정규화한다.</summary>
    public static string NormalizeRoot(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException("경로가 비어 있습니다.", nameof(path));
        }

        string trimmed = path.Trim().Trim('"');

        // "C:" 는 드라이브 상대 경로(현재 디렉터리)로 해석되므로 GetFullPath 전에 루트로 바꾼다.
        if (trimmed.Length == 2 && trimmed[1] == ':')
        {
            trimmed += Path.DirectorySeparatorChar;
        }

        string full = Path.GetFullPath(trimmed);

        // 루트가 아니면 끝의 구분자는 제거해 노드 이름이 중복되지 않게 한다.
        if (full.Length > 3 && full.EndsWith(Path.DirectorySeparatorChar))
        {
            full = full.TrimEnd(Path.DirectorySeparatorChar);
        }

        return full;
    }

    public static string Combine(string directory, string name)
    {
        return directory.EndsWith('\\') ? directory + name : directory + '\\' + name;
    }
}
