using System.Globalization;
using System.Text;

namespace DiskUsage.Core;

public static class CsvExporter
{
    /// <summary>
    /// 스캔 결과를 CSV로 저장한다. maxDepth 를 지정하면 그 깊이까지의 폴더만 기록한다.
    /// Excel에서 바로 열 수 있도록 UTF-8 BOM을 포함한다.
    /// </summary>
    public static int Export(ScanResult result, string filePath, int maxDepth = -1)
    {
        using var writer = new StreamWriter(filePath, false, new UTF8Encoding(true));
        writer.WriteLine("Path,TotalBytes,TotalSize,OwnBytes,FileCount,SubdirectoryCount,PercentOfParent,AccessDenied");

        int written = 0;
        foreach (DirectoryNode node in result.Root.EnumerateDescendants())
        {
            if (maxDepth >= 0 && node.Depth > maxDepth)
            {
                continue;
            }

            writer.Write(Quote(node.FullPath));
            writer.Write(',');
            writer.Write(node.TotalSize.ToString(CultureInfo.InvariantCulture));
            writer.Write(',');
            writer.Write(Quote(SizeFormatter.Format(node.TotalSize)));
            writer.Write(',');
            writer.Write(node.OwnFileSize.ToString(CultureInfo.InvariantCulture));
            writer.Write(',');
            writer.Write(node.TotalFileCount.ToString(CultureInfo.InvariantCulture));
            writer.Write(',');
            writer.Write(node.TotalDirectoryCount.ToString(CultureInfo.InvariantCulture));
            writer.Write(',');
            writer.Write(node.PercentOfParent.ToString("F2", CultureInfo.InvariantCulture));
            writer.Write(',');
            writer.WriteLine(node.AccessDenied ? "1" : "0");
            written++;
        }

        return written;
    }

    private static string Quote(string value)
    {
        return "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
    }
}
