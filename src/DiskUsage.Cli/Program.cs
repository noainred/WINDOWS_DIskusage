using System.Diagnostics;
using System.Globalization;
using System.Text;
using DiskUsage.Core;

namespace DiskUsage.Cli;

internal static class Program
{
    private static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;

        if (args.Length == 0 || args[0] is "-h" or "--help" or "/?")
        {
            PrintUsage();
            return args.Length == 0 ? 1 : 0;
        }

        CommandLineOptions cli;
        try
        {
            cli = CommandLineOptions.Parse(args);
        }
        catch (ArgumentException ex)
        {
            Console.Error.WriteLine("오류: " + ex.Message);
            PrintUsage();
            return 2;
        }

        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            Console.Error.WriteLine();
            Console.Error.WriteLine("취소 중...");
            cts.Cancel();
        };

        var scanner = new DiskScanner(cli.ScanOptions);
        IProgress<ScanProgress>? progress = cli.Quiet ? null : new Progress<ScanProgress>(WriteProgressLine);

        Console.Error.WriteLine($"스캔 시작: {cli.Path}  (스레드 {cli.ScanOptions.ThreadCount}개)");
        var stopwatch = Stopwatch.StartNew();

        ScanResult result;
        try
        {
            result = scanner.Scan(cli.Path, progress, cts.Token);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine("스캔 실패: " + ex.Message);
            return 3;
        }

        stopwatch.Stop();
        if (!cli.Quiet)
        {
            Console.Error.WriteLine();
        }

        PrintResult(result, cli);

        if (cli.CsvPath is not null)
        {
            int rows = CsvExporter.Export(result, cli.CsvPath, cli.Depth);
            Console.Error.WriteLine($"CSV 저장 완료: {cli.CsvPath} ({rows:N0}행)");
        }

        return result.Canceled ? 130 : 0;
    }

    private static void WriteProgressLine(ScanProgress progress)
    {
        string line = string.Format(
            CultureInfo.CurrentCulture,
            "\r폴더 {0,12:N0} | 파일 {1,14:N0} | {2,10} | {3,7:N0} 폴더/초 | 대기 {4,7:N0}",
            progress.DirectoryCount,
            progress.FileCount,
            SizeFormatter.Format(progress.TotalBytes),
            progress.DirectoriesPerSecond,
            progress.QueuedDirectories);

        Console.Error.Write(line.PadRight(96));
    }

    private static void PrintResult(ScanResult result, CommandLineOptions cli)
    {
        Console.WriteLine();
        Console.WriteLine($"경로       : {result.RootPath}");
        Console.WriteLine($"전체 크기  : {SizeFormatter.Format(result.TotalSize)} ({result.TotalSize:N0} 바이트)");
        Console.WriteLine($"폴더/파일  : {result.DirectoryCount:N0}개 / {result.FileCount:N0}개");
        Console.WriteLine($"소요 시간  : {result.Duration.TotalSeconds:F2}초 (스레드 {result.ThreadCount}개)");
        if (result.ErrorCount > 0)
        {
            Console.WriteLine($"접근 실패  : {result.ErrorCount:N0}개 폴더 (권한 부족 등)");
        }

        if (result.Canceled)
        {
            Console.WriteLine("※ 사용자에 의해 취소되어 결과가 불완전합니다.");
        }

        Console.WriteLine();
        Console.WriteLine($"[폴더 트리 - 깊이 {cli.Depth}]");
        PrintTree(result.Root, cli.Depth, cli.Top);

        if (result.TopFiles.Count > 0)
        {
            Console.WriteLine();
            Console.WriteLine($"[가장 큰 파일 {Math.Min(cli.Top, result.TopFiles.Count)}개]");
            for (int i = 0; i < result.TopFiles.Count && i < cli.Top; i++)
            {
                FileEntry file = result.TopFiles[i];
                Console.WriteLine($"{SizeFormatter.Format(file.Size),12}  {file.Path}");
            }
        }

        PrintFileTypes(result, cli.Top);
    }

    /// <summary>GUI의 "파일 형식" 파이 차트와 같은 자료를 콘솔에서는 막대로 보여 준다.</summary>
    private static void PrintFileTypes(ScanResult result, int top)
    {
        IReadOnlyList<PieSlice> slices = PieSliceBuilder.BuildFileTypeSlices(result.ExtensionStats, top);
        if (slices.Count == 0)
        {
            return;
        }

        Console.WriteLine();
        Console.WriteLine("[파일 형식별 사용량]");
        foreach (PieSlice slice in slices)
        {
            Console.WriteLine(string.Format(
                CultureInfo.CurrentCulture,
                "{0,12}  {1} {2,6:F1}%  {3} (파일 {4:N0}개)",
                SizeFormatter.Format(slice.Size),
                Bar(slice.Percent),
                slice.Percent,
                slice.Label,
                slice.FileCount));
        }
    }

    private static string Bar(double percent)
    {
        const int width = 20;
        int filled = (int)Math.Round(Math.Clamp(percent, 0, 100) / 100 * width, MidpointRounding.AwayFromZero);
        return new string('#', filled).PadRight(width, '.');
    }

    private static void PrintTree(DirectoryNode node, int maxDepth, int maxChildren)
    {
        Console.WriteLine($"{SizeFormatter.Format(node.TotalSize),12}  {node.FullPath}");
        PrintChildren(node, 1, maxDepth, maxChildren);
    }

    private static void PrintChildren(DirectoryNode node, int depth, int maxDepth, int maxChildren)
    {
        if (depth > maxDepth)
        {
            return;
        }

        var children = new List<DirectoryNode>(node.Children);
        children.Sort(static (a, b) => b.TotalSize.CompareTo(a.TotalSize));

        int shown = Math.Min(maxChildren, children.Count);
        for (int i = 0; i < shown; i++)
        {
            DirectoryNode child = children[i];
            string indent = new string(' ', depth * 2);
            string marker = child.AccessDenied ? " [접근 거부]" : child.IsReparsePoint ? " [링크]" : string.Empty;
            Console.WriteLine($"{SizeFormatter.Format(child.TotalSize),12}  {indent}{child.Name}{marker}  ({child.PercentOfParent:F1}%)");
            PrintChildren(child, depth + 1, maxDepth, maxChildren);
        }

        if (children.Count > shown)
        {
            Console.WriteLine($"{string.Empty,12}  {new string(' ', depth * 2)}... 그 외 {children.Count - shown:N0}개");
        }
    }

    private static void PrintUsage()
    {
        Console.WriteLine("""
사용법: diskusage <경로> [옵션]

옵션:
  -t, --threads <N>   워커 스레드 수 (기본: 논리 코어 수 x 2, 최대 32)
  -d, --depth <N>     출력할 폴더 트리 깊이 (기본: 2)
  -n, --top <N>       각 단계에서 보여줄 상위 항목 수 (기본: 15)
      --csv <파일>    결과를 CSV로 저장
      --alloc         논리 크기 대신 디스크 점유 크기(클러스터 올림) 사용
      --follow-links  정션/심볼릭 링크를 따라감 (기본: 따라가지 않음)
      --skip-hidden   숨김/시스템 항목 제외
  -q, --quiet         진행률 표시 끄기
  -h, --help          도움말

예시:
  diskusage C:\ -t 24 -d 3
  diskusage "D:\Projects" --csv result.csv --depth 4
""");
    }

    private sealed class CommandLineOptions
    {
        public string Path { get; private set; } = string.Empty;
        public int Depth { get; private set; } = 2;
        public int Top { get; private set; } = 15;
        public string? CsvPath { get; private set; }
        public bool Quiet { get; private set; }
        public ScanOptions ScanOptions { get; } = new();

        public static CommandLineOptions Parse(string[] args)
        {
            var options = new CommandLineOptions();
            bool pathSet = false;

            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                switch (arg)
                {
                    case "-t" or "--threads":
                        options.ScanOptions.ThreadCount = ParseInt(args, ref i, arg);
                        break;
                    case "-d" or "--depth":
                        options.Depth = ParseInt(args, ref i, arg);
                        break;
                    case "-n" or "--top":
                        options.Top = ParseInt(args, ref i, arg);
                        break;
                    case "--csv":
                        options.CsvPath = ParseString(args, ref i, arg);
                        break;
                    case "--alloc":
                        options.ScanOptions.UseAllocationSize = true;
                        break;
                    case "--follow-links":
                        options.ScanOptions.FollowReparsePoints = true;
                        break;
                    case "--skip-hidden":
                        options.ScanOptions.IncludeHiddenAndSystem = false;
                        break;
                    case "-q" or "--quiet":
                        options.Quiet = true;
                        break;
                    default:
                        if (arg.StartsWith('-'))
                        {
                            throw new ArgumentException($"알 수 없는 옵션입니다: {arg}");
                        }

                        if (pathSet)
                        {
                            throw new ArgumentException("경로는 하나만 지정할 수 있습니다.");
                        }

                        options.Path = arg;
                        pathSet = true;
                        break;
                }
            }

            if (!pathSet)
            {
                throw new ArgumentException("스캔할 경로를 지정하세요.");
            }

            return options;
        }

        private static int ParseInt(string[] args, ref int index, string name)
        {
            string value = ParseString(args, ref index, name);
            if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
            {
                throw new ArgumentException($"{name} 값은 숫자여야 합니다: {value}");
            }

            return parsed;
        }

        private static string ParseString(string[] args, ref int index, string name)
        {
            if (index + 1 >= args.Length)
            {
                throw new ArgumentException($"{name} 옵션에 값이 필요합니다.");
            }

            return args[++index];
        }
    }
}
