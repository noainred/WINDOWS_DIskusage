using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace DiskUsage.Core;

/// <summary>
/// 멀티스레드 디스크 사용량 스캐너.
///
/// 동작 방식
///  - 처리할 디렉터리를 공유 스택(ConcurrentStack)에 담고 N개의 워커 스레드가 나눠 가져간다.
///    스택(LIFO)을 쓰면 깊이 우선에 가깝게 진행되어 큐 길이와 캐시 지역성이 모두 유리하다.
///  - 각 워커는 FindFirstFileEx/FindNextFile 로 한 디렉터리를 열거하면서
///    파일 크기는 즉시 더하고, 하위 디렉터리는 다시 스택에 넣는다.
///  - 남은 작업 수(_outstanding)를 Interlocked 로 세어 0이 되면 모든 워커가 종료한다.
/// </summary>
public sealed class DiskScanner
{
    private readonly ScanOptions _options;
    private readonly ConcurrentStack<DirectoryNode> _queue = new();
    private readonly ConcurrentQueue<ScanError> _errors = new();

    private int _outstanding;
    private long _directoryCount;
    private long _fileCount;
    private long _totalBytes;
    private int _errorCount;
    private uint _clusterSize = 4096;
    private DirectoryNode? _lastDirectory;

    public DiskScanner(ScanOptions? options = null)
    {
        _options = (options ?? new ScanOptions()).Clone();
    }

    public ScanOptions Options => _options;

    public Task<ScanResult> ScanAsync(string rootPath, IProgress<ScanProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        return Task.Run(() => Scan(rootPath, progress, cancellationToken), CancellationToken.None);
    }

    /// <summary>지정한 경로를 스캔한다. 호출한 스레드는 완료될 때까지 블로킹된다.</summary>
    public ScanResult Scan(string rootPath, IProgress<ScanProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        string normalized = PathUtil.NormalizeRoot(rootPath);
        Reset();

        if (_options.UseAllocationSize)
        {
            _clusterSize = QueryClusterSize(normalized);
        }

        var root = new DirectoryNode(normalized, null);
        var stopwatch = Stopwatch.StartNew();

        Interlocked.Increment(ref _outstanding);
        _queue.Push(root);

        int threadCount = _options.ThreadCount;
        var collectors = new TopFileCollector[threadCount];
        var extensions = new ExtensionAccumulator?[threadCount];
        var workers = new Thread[threadCount];

        for (int i = 0; i < threadCount; i++)
        {
            int index = i;
            collectors[index] = new TopFileCollector(_options.TopFileCount);

            // 워커마다 따로 누적해 두었다가 마지막에 합치므로 스캔 중에는 공유 상태가 없다.
            extensions[index] = _options.CollectExtensionStats ? new ExtensionAccumulator() : null;
            workers[index] = new Thread(() => WorkerLoop(collectors[index], extensions[index], cancellationToken))
            {
                IsBackground = true,
                Name = $"DiskScan-{index}",
            };
            workers[index].Start();
        }

        using (var progressLoop = new ProgressReporter(this, progress, stopwatch, _options.ProgressIntervalMs))
        {
            for (int i = 0; i < workers.Length; i++)
            {
                workers[i].Join();
            }
        }

        stopwatch.Stop();

        // 취소되었을 때는 누적이 중간에 끊겼을 수 있으므로 항상 다시 계산한다.
        root.RecomputeTotals();

        progress?.Report(CreateProgress(stopwatch.Elapsed));

        return new ScanResult
        {
            Root = root,
            RootPath = normalized,
            Duration = stopwatch.Elapsed,
            Canceled = cancellationToken.IsCancellationRequested,
            DirectoryCount = Interlocked.Read(ref _directoryCount),
            FileCount = Interlocked.Read(ref _fileCount),
            ThreadCount = threadCount,
            TopFiles = TopFileCollector.Merge(collectors, _options.TopFileCount),
            ExtensionStats = _options.CollectExtensionStats
                ? ExtensionAccumulator.Merge(extensions)
                : Array.Empty<ExtensionStat>(),
            Errors = _errors.ToArray(),
            ErrorCount = Volatile.Read(ref _errorCount),
        };
    }

    private void Reset()
    {
        _queue.Clear();
        _errors.Clear();
        _outstanding = 0;
        _directoryCount = 0;
        _fileCount = 0;
        _totalBytes = 0;
        _errorCount = 0;
        _lastDirectory = null;
    }

    private void WorkerLoop(TopFileCollector collector, ExtensionAccumulator? extensions, CancellationToken cancellationToken)
    {
        int idleSpins = 0;

        while (!cancellationToken.IsCancellationRequested)
        {
            if (_queue.TryPop(out DirectoryNode? node))
            {
                idleSpins = 0;
                try
                {
                    ProcessDirectory(node, collector, extensions, cancellationToken);
                }
                finally
                {
                    Interlocked.Decrement(ref _outstanding);
                }

                continue;
            }

            // 스택이 비었어도 다른 워커가 하위 폴더를 넣어줄 수 있으므로 남은 작업 수로 종료를 판단한다.
            if (Volatile.Read(ref _outstanding) <= 0)
            {
                break;
            }

            idleSpins++;
            if (idleSpins < 32)
            {
                Thread.SpinWait(64);
            }
            else
            {
                Thread.Sleep(1);
            }
        }
    }

    private unsafe void ProcessDirectory(
        DirectoryNode node,
        TopFileCollector collector,
        ExtensionAccumulator? extensions,
        CancellationToken cancellationToken)
    {
        string path = node.FullPath;
        IntPtr handle = NativeMethods.FindFirstFileEx(
            PathUtil.ToSearchPattern(path),
            NativeMethods.FindExInfoBasic,
            out NativeMethods.Win32FindData data,
            NativeMethods.FindExSearchNameMatch,
            IntPtr.Zero,
            NativeMethods.FindFirstExLargeFetch);

        if (handle == NativeMethods.InvalidHandleValue)
        {
            int error = Marshal.GetLastWin32Error();
            if (error == NativeMethods.ErrorAccessDenied)
            {
                node.AccessDenied = true;
            }

            RecordError(path, error);
            Interlocked.Increment(ref _directoryCount);
            node._children = Array.Empty<DirectoryNode>();
            CompleteNode(node);
            return;
        }

        List<DirectoryNode>? children = null;
        List<DirectoryNode>? queueable = null;
        long ownSize = 0;
        int ownFiles = 0;

        try
        {
            do
            {
                uint attributes = data.dwFileAttributes;
                bool isReparsePoint = (attributes & NativeMethods.FileAttributeReparsePoint) != 0;

                if (!_options.IncludeHiddenAndSystem &&
                    (attributes & (NativeMethods.FileAttributeHidden | NativeMethods.FileAttributeSystem)) != 0)
                {
                    continue;
                }

                if ((attributes & NativeMethods.FileAttributeDirectory) != 0)
                {
                    // data 는 스택의 지역 변수라 이미 고정되어 있어 fixed 문 없이 포인터를 얻을 수 있다.
                    char* namePtr = data.cFileName;
                    if (IsDotEntry(namePtr))
                    {
                        continue;
                    }

                    var child = new DirectoryNode(new string(namePtr), node);
                    (children ??= new List<DirectoryNode>()).Add(child);

                    if (isReparsePoint && !_options.FollowReparsePoints)
                    {
                        // 링크는 크기 0인 잎 노드로 남긴다(원본 폴더에서 이미 집계됨).
                        child.IsReparsePoint = true;
                        child._children = Array.Empty<DirectoryNode>();
                    }
                    else if (child.Depth >= _options.MaxDepth)
                    {
                        // 안전 장치: 비정상적으로 깊은 경로는 더 내려가지 않는다.
                        child._children = Array.Empty<DirectoryNode>();
                    }
                    else
                    {
                        (queueable ??= new List<DirectoryNode>()).Add(child);
                    }

                    continue;
                }

                if (isReparsePoint && !_options.FollowReparsePoints)
                {
                    continue;
                }

                long size = ((long)data.nFileSizeHigh << 32) | data.nFileSizeLow;
                if (_options.UseAllocationSize)
                {
                    size = RoundUpToCluster(size, _clusterSize);
                }

                ownSize += size;
                ownFiles++;

                if (extensions is not null)
                {
                    // 확장자는 열거 결과 버퍼에서 바로 읽는다(문자열은 처음 보는 확장자일 때만 만든다).
                    extensions.AddFile(MemoryMarshal.CreateReadOnlySpanFromNullTerminated(data.cFileName), size);
                }

                if (collector.WouldAccept(size))
                {
                    // 상위 목록에 들어갈 후보일 때만 이름 문자열을 만든다.
                    collector.Add(node, new string(data.cFileName), size);
                }
            }
            while (!cancellationToken.IsCancellationRequested && NativeMethods.FindNextFile(handle, out data));
        }
        finally
        {
            NativeMethods.FindClose(handle);
        }

        node.OwnFileSize = ownSize;
        node.OwnFileCount = ownFiles;
        node._children = children is null ? Array.Empty<DirectoryNode>() : children.ToArray();

        Interlocked.Add(ref node._totalSize, ownSize);
        Interlocked.Add(ref node._totalFileCount, ownFiles);
        Interlocked.Add(ref _totalBytes, ownSize);
        Interlocked.Add(ref _fileCount, ownFiles);
        Interlocked.Increment(ref _directoryCount);
        _lastDirectory = node;

        if (queueable is null || queueable.Count == 0)
        {
            CompleteNode(node);
            return;
        }

        // 자식을 큐에 넣기 전에 대기 카운터를 먼저 설정해야 조기 완료 판정을 피할 수 있다.
        Volatile.Write(ref node._pendingChildren, queueable.Count);
        Interlocked.Add(ref _outstanding, queueable.Count);
        _queue.PushRange(queueable.ToArray());
    }

    /// <summary>
    /// 한 노드의 처리가 끝나면 합계를 부모로 올린다. 마지막 자식이 끝난 부모는 이어서 완료 처리한다.
    /// </summary>
    private static void CompleteNode(DirectoryNode node)
    {
        DirectoryNode current = node;
        while (true)
        {
            DirectoryNode? parent = current.Parent;
            if (parent is null)
            {
                return;
            }

            Interlocked.Add(ref parent._totalSize, Interlocked.Read(ref current._totalSize));
            Interlocked.Add(ref parent._totalFileCount, Interlocked.Read(ref current._totalFileCount));
            Interlocked.Add(ref parent._totalDirectoryCount, Volatile.Read(ref current._totalDirectoryCount) + 1);

            if (Interlocked.Decrement(ref parent._pendingChildren) != 0)
            {
                return;
            }

            current = parent;
        }
    }

    private static unsafe bool IsDotEntry(char* name)
    {
        if (name[0] != '.')
        {
            return false;
        }

        return name[1] == '\0' || (name[1] == '.' && name[2] == '\0');
    }

    private static long RoundUpToCluster(long size, uint clusterSize)
    {
        if (clusterSize == 0)
        {
            return size;
        }

        long remainder = size % clusterSize;
        return remainder == 0 ? size : size + (clusterSize - remainder);
    }

    private static uint QueryClusterSize(string path)
    {
        try
        {
            string? root = Path.GetPathRoot(path);
            if (!string.IsNullOrEmpty(root) &&
                NativeMethods.GetDiskFreeSpace(root, out uint sectorsPerCluster, out uint bytesPerSector, out _, out _))
            {
                uint size = sectorsPerCluster * bytesPerSector;
                if (size > 0)
                {
                    return size;
                }
            }
        }
        catch (ArgumentException)
        {
            // 경로에서 루트를 얻지 못하면 기본값을 사용한다.
        }

        return 4096;
    }

    private void RecordError(string path, int errorCode)
    {
        Interlocked.Increment(ref _errorCount);
        if (_errors.Count >= _options.MaxStoredErrors)
        {
            return;
        }

        string message;
        try
        {
            message = new Win32Exception(errorCode).Message;
        }
        catch (Exception)
        {
            message = $"Win32 error {errorCode}";
        }

        _errors.Enqueue(new ScanError(path, errorCode, message));
    }

    private ScanProgress CreateProgress(TimeSpan elapsed)
    {
        return new ScanProgress
        {
            DirectoryCount = Interlocked.Read(ref _directoryCount),
            FileCount = Interlocked.Read(ref _fileCount),
            TotalBytes = Interlocked.Read(ref _totalBytes),
            ErrorCount = Volatile.Read(ref _errorCount),
            QueuedDirectories = Math.Max(0, Volatile.Read(ref _outstanding)),
            Elapsed = elapsed,
            CurrentPath = _lastDirectory?.FullPath,
        };
    }

    /// <summary>워커가 아닌 별도 스레드에서 일정 주기로 진행률을 보고한다.</summary>
    private sealed class ProgressReporter : IDisposable
    {
        private readonly CancellationTokenSource _cts = new();
        private readonly Thread? _thread;

        public ProgressReporter(DiskScanner scanner, IProgress<ScanProgress>? progress, Stopwatch stopwatch, int intervalMs)
        {
            if (progress is null)
            {
                return;
            }

            _thread = new Thread(() =>
            {
                while (!_cts.Token.WaitHandle.WaitOne(Math.Max(50, intervalMs)))
                {
                    progress.Report(scanner.CreateProgress(stopwatch.Elapsed));
                }
            })
            {
                IsBackground = true,
                Name = "DiskScan-Progress",
            };
            _thread.Start();
        }

        public void Dispose()
        {
            _cts.Cancel();
            _thread?.Join(500);
            _cts.Dispose();
        }
    }
}
