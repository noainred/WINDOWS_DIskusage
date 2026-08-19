using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using System.Windows;
using DiskUsage.Core;
using Microsoft.Win32;

namespace DiskUsage.App.ViewModels;

public sealed class MainViewModel : ViewModelBase
{
    private const int TopFolderCount = 200;

    /// <summary>탭 순서(XAML)와 맞춘다. "파이 차트로 보기" 에서 탭을 전환할 때 쓴다.</summary>
    private const int ChartTabIndex = 1;

    private CancellationTokenSource? _cancellation;
    private ScanResult? _result;
    private DirectoryNode? _chartNode;

    private string _selectedPath = @"C:\";
    private int _threadCount = ScanOptions.DefaultThreadCount;
    private bool _useAllocationSize;
    private bool _followReparsePoints;
    private bool _includeHiddenAndSystem = true;
    private bool _isScanning;
    private string _statusText = "스캔할 드라이브나 폴더를 고른 뒤 [스캔 시작]을 누르세요.";
    private string _progressText = string.Empty;
    private string _currentPathText = string.Empty;
    private string _summaryText = string.Empty;
    private int _selectedTabIndex;
    private int _chartSliceCount = PieSliceBuilder.DefaultMaxSlices;
    private PieSliceViewModel? _selectedSlice;
    private PieSliceViewModel? _selectedFileTypeSlice;
    private string _chartCenterTitle = string.Empty;
    private string _chartCenterSubtitle = string.Empty;
    private string _chartHintText = "스캔을 실행하면 폴더 구성이 파이 차트로 표시됩니다.";
    private string _fileTypeCenterTitle = "파일 형식";
    private string _fileTypeCenterSubtitle = string.Empty;
    private string _fileTypeHintText = "스캔을 실행하면 확장자별 사용량이 표시됩니다.";

    public MainViewModel()
    {
        Drives = new ObservableCollection<string>(GetDriveList());
        if (Drives.Count > 0 && !Drives.Contains(_selectedPath))
        {
            _selectedPath = Drives[0];
        }

        ScanCommand = new RelayCommand(async _ => await ScanAsync().ConfigureAwait(true), _ => !IsScanning);
        CancelCommand = new RelayCommand(_ => Cancel(), _ => IsScanning);
        BrowseCommand = new RelayCommand(_ => Browse(), _ => !IsScanning);
        ExportCsvCommand = new RelayCommand(_ => ExportCsv(), _ => !IsScanning && _result is not null);
        OpenInExplorerCommand = new RelayCommand(OpenInExplorer);
        CopyPathCommand = new RelayCommand(CopyPath);
        RestartAsAdminCommand = new RelayCommand(_ => RestartAsAdmin(), _ => !IsElevated);
        ChartNavigateCommand = new RelayCommand(ChartNavigate);
        ChartUpCommand = new RelayCommand(_ => ChartUp(), _ => _chartNode?.Parent is not null);
        ChartHomeCommand = new RelayCommand(_ => ShowInChart(_result?.Root), _ => _result is not null);
        ShowInChartCommand = new RelayCommand(parameter => ShowInChart(GetNode(parameter)));
    }

    public ObservableCollection<string> Drives { get; }

    public ObservableCollection<NodeViewModel> RootNodes { get; } = new();

    public ObservableCollection<FolderRowViewModel> TopFolders { get; } = new();

    public ObservableCollection<FileRowViewModel> TopFiles { get; } = new();

    public ObservableCollection<ErrorRowViewModel> Errors { get; } = new();

    /// <summary>현재 보고 있는 폴더의 구성(파이 차트 + 범례).</summary>
    public ObservableCollection<PieSliceViewModel> ChartSlices { get; } = new();

    /// <summary>파이 차트 위쪽의 경로 이동 단추들.</summary>
    public ObservableCollection<ChartCrumbViewModel> ChartCrumbs { get; } = new();

    /// <summary>확장자별 사용량(파이 차트 + 범례).</summary>
    public ObservableCollection<PieSliceViewModel> FileTypeSlices { get; } = new();

    public IReadOnlyList<int> SliceCountOptions { get; } = new[] { 6, 8, 10, 12, 16, 20, 24 };

    public RelayCommand ScanCommand { get; }

    public RelayCommand CancelCommand { get; }

    public RelayCommand BrowseCommand { get; }

    public RelayCommand ExportCsvCommand { get; }

    public RelayCommand OpenInExplorerCommand { get; }

    public RelayCommand CopyPathCommand { get; }

    public RelayCommand RestartAsAdminCommand { get; }

    public RelayCommand ChartNavigateCommand { get; }

    public RelayCommand ChartUpCommand { get; }

    public RelayCommand ChartHomeCommand { get; }

    public RelayCommand ShowInChartCommand { get; }

    public static bool IsElevated
    {
        get
        {
            try
            {
                using WindowsIdentity identity = WindowsIdentity.GetCurrent();
                return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch (Exception)
            {
                return false;
            }
        }
    }

    public string ElevationText => IsElevated ? "관리자 권한으로 실행 중" : "관리자 권한으로 다시 실행";

    public string SelectedPath
    {
        get => _selectedPath;
        set => SetProperty(ref _selectedPath, value);
    }

    public int ThreadCount
    {
        get => _threadCount;
        set => SetProperty(ref _threadCount, Math.Clamp(value, 1, 128));
    }

    public bool UseAllocationSize
    {
        get => _useAllocationSize;
        set => SetProperty(ref _useAllocationSize, value);
    }

    public bool FollowReparsePoints
    {
        get => _followReparsePoints;
        set => SetProperty(ref _followReparsePoints, value);
    }

    public bool IncludeHiddenAndSystem
    {
        get => _includeHiddenAndSystem;
        set => SetProperty(ref _includeHiddenAndSystem, value);
    }

    public bool IsScanning
    {
        get => _isScanning;
        private set
        {
            if (SetProperty(ref _isScanning, value))
            {
                OnPropertyChanged(nameof(IsNotScanning));
                ScanCommand.RaiseCanExecuteChanged();
                CancelCommand.RaiseCanExecuteChanged();
                BrowseCommand.RaiseCanExecuteChanged();
                ExportCsvCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool IsNotScanning => !IsScanning;

    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    public string ProgressText
    {
        get => _progressText;
        private set => SetProperty(ref _progressText, value);
    }

    public string CurrentPathText
    {
        get => _currentPathText;
        private set => SetProperty(ref _currentPathText, value);
    }

    public string SummaryText
    {
        get => _summaryText;
        private set => SetProperty(ref _summaryText, value);
    }

    public int SelectedTabIndex
    {
        get => _selectedTabIndex;
        set => SetProperty(ref _selectedTabIndex, value);
    }

    /// <summary>파이 차트에 따로 표시할 조각 수. 나머지는 "기타"로 묶인다.</summary>
    public int ChartSliceCount
    {
        get => _chartSliceCount;
        set
        {
            if (SetProperty(ref _chartSliceCount, Math.Clamp(value, PieSliceBuilder.MinSlices, PieSliceBuilder.MaxSlices)))
            {
                RebuildChart();
                RebuildFileTypeChart();
            }
        }
    }

    public PieSliceViewModel? SelectedSlice
    {
        get => _selectedSlice;
        set => SetProperty(ref _selectedSlice, value);
    }

    public PieSliceViewModel? SelectedFileTypeSlice
    {
        get => _selectedFileTypeSlice;
        set => SetProperty(ref _selectedFileTypeSlice, value);
    }

    public string ChartCenterTitle
    {
        get => _chartCenterTitle;
        private set => SetProperty(ref _chartCenterTitle, value);
    }

    public string ChartCenterSubtitle
    {
        get => _chartCenterSubtitle;
        private set => SetProperty(ref _chartCenterSubtitle, value);
    }

    public string ChartHintText
    {
        get => _chartHintText;
        private set => SetProperty(ref _chartHintText, value);
    }

    public string FileTypeCenterTitle
    {
        get => _fileTypeCenterTitle;
        private set => SetProperty(ref _fileTypeCenterTitle, value);
    }

    public string FileTypeCenterSubtitle
    {
        get => _fileTypeCenterSubtitle;
        private set => SetProperty(ref _fileTypeCenterSubtitle, value);
    }

    public string FileTypeHintText
    {
        get => _fileTypeHintText;
        private set => SetProperty(ref _fileTypeHintText, value);
    }

    /// <summary>파이 차트에서 조각(또는 범례 행)을 눌렀을 때 그 폴더 안으로 들어간다.</summary>
    public void DrillInto(object? item)
    {
        if (item is PieSliceViewModel { CanDrillDown: true, Node: { } node })
        {
            ShowInChart(node);
        }
    }

    /// <summary>지정한 폴더를 파이 차트 화면에 띄우고 그 탭으로 전환한다.</summary>
    public void ShowInChart(DirectoryNode? node) => SetChartNode(node, switchTab: true);

    private void SetChartNode(DirectoryNode? node, bool switchTab)
    {
        if (node is null)
        {
            return;
        }

        _chartNode = node;
        if (switchTab)
        {
            SelectedTabIndex = ChartTabIndex;
        }

        RebuildChart();
    }

    private void ChartNavigate(object? parameter)
    {
        switch (parameter)
        {
            case ChartCrumbViewModel crumb:
                ShowInChart(crumb.Node);
                break;
            case PieSliceViewModel slice:
                DrillInto(slice);
                break;
            case DirectoryNode node:
                ShowInChart(node);
                break;
        }
    }

    private void ChartUp()
    {
        if (_chartNode?.Parent is { } parent)
        {
            ShowInChart(parent);
        }
    }

    private void RebuildChart()
    {
        ChartSlices.Clear();
        ChartCrumbs.Clear();
        SelectedSlice = null;

        DirectoryNode? node = _chartNode;
        ChartUpCommand.RaiseCanExecuteChanged();
        ChartHomeCommand.RaiseCanExecuteChanged();

        if (node is null)
        {
            ChartCenterTitle = string.Empty;
            ChartCenterSubtitle = string.Empty;
            ChartHintText = "스캔을 실행하면 폴더 구성이 파이 차트로 표시됩니다.";
            return;
        }

        var crumbs = new List<ChartCrumbViewModel>();
        for (DirectoryNode? current = node; current is not null; current = current.Parent)
        {
            crumbs.Add(new ChartCrumbViewModel(current, ReferenceEquals(current, node)));
        }

        crumbs.Reverse();
        foreach (ChartCrumbViewModel crumb in crumbs)
        {
            ChartCrumbs.Add(crumb);
        }

        int colorIndex = 0;
        foreach (PieSlice slice in PieSliceBuilder.BuildFolderSlices(node, ChartSliceCount))
        {
            ChartSlices.Add(new PieSliceViewModel(slice, colorIndex++));
        }

        ChartCenterTitle = node.Name;
        ChartCenterSubtitle = SizeFormatter.Format(node.TotalSize);
        ChartHintText = ChartSlices.Count == 0
            ? node.AccessDenied
                ? "이 폴더는 권한이 없어 내용을 읽지 못했습니다."
                : "이 폴더에는 표시할 하위 항목이 없습니다."
            : $"{node.FullPath}  ·  하위 폴더 {SizeFormatter.FormatCount(node.TotalDirectoryCount)}개  ·  " +
              $"파일 {SizeFormatter.FormatCount(node.TotalFileCount)}개  ·  조각을 클릭하면 그 폴더로 들어갑니다.";
    }

    private void RebuildFileTypeChart()
    {
        FileTypeSlices.Clear();
        SelectedFileTypeSlice = null;

        IReadOnlyList<ExtensionStat> stats = _result?.ExtensionStats ?? Array.Empty<ExtensionStat>();
        int colorIndex = 0;
        long total = 0;
        foreach (PieSlice slice in PieSliceBuilder.BuildFileTypeSlices(stats, ChartSliceCount))
        {
            FileTypeSlices.Add(new PieSliceViewModel(slice, colorIndex++));
            total += slice.Size;
        }

        FileTypeCenterTitle = "파일 형식";
        FileTypeCenterSubtitle = FileTypeSlices.Count == 0 ? string.Empty : SizeFormatter.Format(total);
        FileTypeHintText = FileTypeSlices.Count == 0
            ? "스캔을 실행하면 확장자별 사용량이 표시됩니다."
            : $"확장자 {SizeFormatter.FormatCount(stats.Count)}종  ·  스캔 전체 기준입니다.";
    }

    private async Task ScanAsync()
    {
        if (IsScanning)
        {
            return;
        }

        string path = SelectedPath;
        if (string.IsNullOrWhiteSpace(path))
        {
            StatusText = "경로를 입력하세요.";
            return;
        }

        if (!Directory.Exists(path))
        {
            StatusText = $"경로를 찾을 수 없습니다: {path}";
            return;
        }

        var options = new ScanOptions
        {
            ThreadCount = ThreadCount,
            UseAllocationSize = UseAllocationSize,
            FollowReparsePoints = FollowReparsePoints,
            IncludeHiddenAndSystem = IncludeHiddenAndSystem,
            TopFileCount = 200,
        };

        RootNodes.Clear();
        TopFolders.Clear();
        TopFiles.Clear();
        Errors.Clear();
        _result = null;
        _chartNode = null;
        RebuildChart();
        RebuildFileTypeChart();
        SummaryText = string.Empty;

        _cancellation = new CancellationTokenSource();
        IsScanning = true;
        StatusText = "스캔 중...";

        // Progress 는 UI 스레드에서 만들어야 콜백이 UI 스레드로 전달된다.
        var progress = new Progress<ScanProgress>(OnProgress);
        var scanner = new DiskScanner(options);
        CancellationToken token = _cancellation.Token;

        try
        {
            ScanResult result = await Task.Run(() => scanner.Scan(path, progress, token)).ConfigureAwait(true);

            List<FolderRowViewModel> topFolders = await Task.Run(() =>
            {
                var rows = new List<FolderRowViewModel>();
                int rank = 1;
                foreach (DirectoryNode node in result.GetTopDirectories(TopFolderCount))
                {
                    rows.Add(new FolderRowViewModel(rank++, node, result.TotalSize));
                }

                return rows;
            }).ConfigureAwait(true);

            _result = result;
            ApplyResult(result, topFolders);
        }
        catch (Exception ex)
        {
            StatusText = "스캔 실패: " + ex.Message;
        }
        finally
        {
            IsScanning = false;
            _cancellation?.Dispose();
            _cancellation = null;
            ExportCsvCommand.RaiseCanExecuteChanged();
        }
    }

    private void ApplyResult(ScanResult result, List<FolderRowViewModel> topFolders)
    {
        var rootViewModel = new NodeViewModel(result.Root) { IsExpanded = true };
        RootNodes.Add(rootViewModel);

        foreach (FolderRowViewModel row in topFolders)
        {
            TopFolders.Add(row);
        }

        int rank = 1;
        foreach (FileEntry file in result.TopFiles)
        {
            TopFiles.Add(new FileRowViewModel(rank++, file));
        }

        foreach (ScanError error in result.Errors)
        {
            Errors.Add(new ErrorRowViewModel(error));
        }

        // 파이 차트는 루트에서 시작하고, 탭은 사용자가 보던 자리를 그대로 둔다.
        SetChartNode(result.Root, switchTab: false);
        RebuildFileTypeChart();

        double seconds = result.Duration.TotalSeconds;
        SummaryText =
            $"{result.RootPath}  ·  {SizeFormatter.Format(result.TotalSize)}  ·  " +
            $"폴더 {SizeFormatter.FormatCount(result.DirectoryCount)}개  ·  파일 {SizeFormatter.FormatCount(result.FileCount)}개  ·  " +
            $"{seconds:F2}초 (스레드 {result.ThreadCount}개, 초당 {result.DirectoryCount / Math.Max(seconds, 0.001):N0}개 폴더)";

        StatusText = result.Canceled
            ? "취소되었습니다. 아래 결과는 취소 시점까지 스캔한 내용입니다."
            : result.ErrorCount > 0
                ? $"완료. 권한 등의 이유로 {result.ErrorCount:N0}개 폴더를 읽지 못했습니다(‘읽지 못한 경로’ 탭 참고)."
                : "완료.";

        CurrentPathText = string.Empty;
    }

    private void OnProgress(ScanProgress progress)
    {
        ProgressText =
            $"폴더 {SizeFormatter.FormatCount(progress.DirectoryCount)}개 · " +
            $"파일 {SizeFormatter.FormatCount(progress.FileCount)}개 · " +
            $"{SizeFormatter.Format(progress.TotalBytes)} · " +
            $"{progress.DirectoriesPerSecond:N0} 폴더/초 · " +
            $"대기 {SizeFormatter.FormatCount(progress.QueuedDirectories)}개 · " +
            $"{progress.Elapsed.TotalSeconds:F1}초";

        CurrentPathText = progress.CurrentPath ?? string.Empty;
    }

    private void Cancel()
    {
        _cancellation?.Cancel();
        StatusText = "취소 중...";
    }

    private void Browse()
    {
        var dialog = new OpenFolderDialog
        {
            Title = "스캔할 폴더 선택",
            Multiselect = false,
        };

        if (Directory.Exists(SelectedPath))
        {
            dialog.InitialDirectory = SelectedPath;
        }

        if (dialog.ShowDialog() == true)
        {
            SelectedPath = dialog.FolderName;
        }
    }

    private void ExportCsv()
    {
        if (_result is null)
        {
            return;
        }

        var dialog = new SaveFileDialog
        {
            Title = "CSV로 내보내기",
            Filter = "CSV 파일 (*.csv)|*.csv|모든 파일 (*.*)|*.*",
            FileName = "diskusage.csv",
            DefaultExt = ".csv",
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            int rows = CsvExporter.Export(_result, dialog.FileName);
            StatusText = $"CSV 저장 완료: {dialog.FileName} ({rows:N0}행)";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusText = "CSV 저장 실패: " + ex.Message;
        }
    }

    private void OpenInExplorer(object? parameter)
    {
        string? path = GetPath(parameter);
        if (string.IsNullOrEmpty(path))
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = File.Exists(path) ? $"/select,\"{path}\"" : $"\"{path}\"",
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            StatusText = "탐색기 열기 실패: " + ex.Message;
        }
    }

    private void CopyPath(object? parameter)
    {
        string? path = GetPath(parameter);
        if (string.IsNullOrEmpty(path))
        {
            return;
        }

        try
        {
            Clipboard.SetText(path);
            StatusText = "경로를 복사했습니다: " + path;
        }
        catch (Exception ex)
        {
            StatusText = "클립보드 복사 실패: " + ex.Message;
        }
    }

    private void RestartAsAdmin()
    {
        string? executable = Environment.ProcessPath;
        if (string.IsNullOrEmpty(executable))
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = executable,
                UseShellExecute = true,
                Verb = "runas",
            });

            Application.Current.Shutdown();
        }
        catch (Exception ex)
        {
            StatusText = "관리자 권한 실행이 취소되었습니다: " + ex.Message;
        }
    }

    private static string? GetPath(object? parameter) => parameter switch
    {
        NodeViewModel node => node.FullPath,
        FolderRowViewModel folder => folder.FullPath,
        FileRowViewModel file => file.FullPath,
        ErrorRowViewModel error => error.FullPath,
        PieSliceViewModel slice => slice.FullPath,
        ChartCrumbViewModel crumb => crumb.Node.FullPath,
        string text => text,
        _ => null,
    };

    private static DirectoryNode? GetNode(object? parameter) => parameter switch
    {
        NodeViewModel node => node.Node,
        FolderRowViewModel folder => folder.Node,
        PieSliceViewModel slice => slice.Node,
        ChartCrumbViewModel crumb => crumb.Node,
        DirectoryNode node => node,
        _ => null,
    };

    private static List<string> GetDriveList()
    {
        var paths = new List<string>();

        DriveInfo[] drives;
        try
        {
            drives = DriveInfo.GetDrives();
        }
        catch (IOException)
        {
            return paths;
        }

        foreach (DriveInfo drive in drives)
        {
            try
            {
                if (drive.IsReady)
                {
                    paths.Add(drive.RootDirectory.FullName);
                }
            }
            catch (IOException)
            {
                // 준비되지 않은 드라이브는 건너뛴다.
            }
        }

        return paths;
    }
}
