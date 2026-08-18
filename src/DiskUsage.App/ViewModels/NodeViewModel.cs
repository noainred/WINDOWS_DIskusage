using System.Collections.ObjectModel;
using DiskUsage.Core;

namespace DiskUsage.App.ViewModels;

/// <summary>
/// 트리 뷰 한 줄. 자식 뷰모델은 실제로 화면에 필요할 때 만들어
/// 수십만 개 폴더가 있어도 즉시 결과를 띄울 수 있게 한다.
/// </summary>
public sealed class NodeViewModel : ViewModelBase
{
    private readonly DirectoryNode _node;
    private ObservableCollection<NodeViewModel>? _children;
    private bool _isExpanded;

    public NodeViewModel(DirectoryNode node)
    {
        _node = node;
    }

    public DirectoryNode Node => _node;

    public string Name => _node.Name;

    public string FullPath => _node.FullPath;

    public long TotalSize => _node.TotalSize;

    public string SizeText => SizeFormatter.Format(_node.TotalSize);

    public double Percent => _node.PercentOfParent;

    public string PercentText => Percent.ToString("F1") + "%";

    public string FileCountText => SizeFormatter.FormatCount(_node.TotalFileCount);

    public string FolderCountText => SizeFormatter.FormatCount(_node.TotalDirectoryCount);

    public string Note =>
        _node.AccessDenied ? "접근 거부" :
        _node.IsReparsePoint ? "링크" :
        string.Empty;

    public bool IsExpanded
    {
        get => _isExpanded;
        set => SetProperty(ref _isExpanded, value);
    }

    public ObservableCollection<NodeViewModel> Children => _children ??= CreateChildren();

    private ObservableCollection<NodeViewModel> CreateChildren()
    {
        var children = new List<DirectoryNode>(_node.Children);
        children.Sort(static (a, b) => b.TotalSize.CompareTo(a.TotalSize));

        var result = new ObservableCollection<NodeViewModel>();
        foreach (DirectoryNode child in children)
        {
            result.Add(new NodeViewModel(child));
        }

        return result;
    }
}
