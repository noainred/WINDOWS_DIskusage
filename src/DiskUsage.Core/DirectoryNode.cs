using System.Text;

namespace DiskUsage.Core;

/// <summary>
/// 스캔 결과 트리의 노드. 하위 합계는 각 디렉터리 처리가 끝날 때 부모 방향으로
/// Interlocked 누적되므로, 스캔 도중에도 대략적인 합계를 읽을 수 있다.
/// </summary>
public sealed class DirectoryNode
{
    internal long _totalSize;
    internal long _totalFileCount;
    internal int _totalDirectoryCount;
    internal int _pendingChildren;
    internal DirectoryNode[]? _children;

    public DirectoryNode(string name, DirectoryNode? parent)
    {
        Name = name;
        Parent = parent;
        Depth = parent is null ? 0 : parent.Depth + 1;
    }

    public string Name { get; }

    public DirectoryNode? Parent { get; }

    public int Depth { get; }

    /// <summary>이 폴더에 직접 들어 있는 파일들의 크기 합.</summary>
    public long OwnFileSize { get; internal set; }

    /// <summary>이 폴더에 직접 들어 있는 파일 개수.</summary>
    public int OwnFileCount { get; internal set; }

    /// <summary>권한 부족 등으로 내용을 읽지 못한 폴더.</summary>
    public bool AccessDenied { get; internal set; }

    /// <summary>정션/심볼릭 링크라서 따라 들어가지 않은 폴더.</summary>
    public bool IsReparsePoint { get; internal set; }

    public IReadOnlyList<DirectoryNode> Children => _children ?? (IReadOnlyList<DirectoryNode>)Array.Empty<DirectoryNode>();

    /// <summary>하위 폴더를 포함한 전체 크기.</summary>
    public long TotalSize => Interlocked.Read(ref _totalSize);

    public long TotalFileCount => Interlocked.Read(ref _totalFileCount);

    public int TotalDirectoryCount => Volatile.Read(ref _totalDirectoryCount);

    public string FullPath
    {
        get
        {
            if (Parent is null)
            {
                return Name;
            }

            var parts = new List<string>(Depth);
            DirectoryNode node = this;
            while (node.Parent is not null)
            {
                parts.Add(node.Name);
                node = node.Parent;
            }

            var builder = new StringBuilder(node.Name);
            for (int i = parts.Count - 1; i >= 0; i--)
            {
                if (builder.Length == 0 || builder[builder.Length - 1] != '\\')
                {
                    builder.Append('\\');
                }

                builder.Append(parts[i]);
            }

            return builder.ToString();
        }
    }

    /// <summary>부모 폴더 대비 크기 비율(%).</summary>
    public double PercentOfParent
    {
        get
        {
            long parentSize = Parent?.TotalSize ?? TotalSize;
            return parentSize > 0 ? TotalSize * 100.0 / parentSize : 0;
        }
    }

    /// <summary>자기 자신을 포함한 모든 하위 노드를 순회한다(재귀 없이).</summary>
    public IEnumerable<DirectoryNode> EnumerateDescendants()
    {
        var stack = new Stack<DirectoryNode>();
        stack.Push(this);
        while (stack.Count > 0)
        {
            DirectoryNode node = stack.Pop();
            yield return node;

            DirectoryNode[]? children = node._children;
            if (children is null)
            {
                continue;
            }

            for (int i = 0; i < children.Length; i++)
            {
                stack.Push(children[i]);
            }
        }
    }

    /// <summary>
    /// 트리 전체의 합계를 후위 순회로 다시 계산한다.
    /// 스캔이 취소되어 누적이 중간에 끊긴 경우에도 결과를 일관되게 만든다.
    /// </summary>
    public void RecomputeTotals()
    {
        var stack = new Stack<(DirectoryNode Node, bool Visited)>();
        stack.Push((this, false));

        while (stack.Count > 0)
        {
            (DirectoryNode node, bool visited) = stack.Pop();
            DirectoryNode[] children = node._children ?? Array.Empty<DirectoryNode>();

            if (!visited)
            {
                stack.Push((node, true));
                for (int i = 0; i < children.Length; i++)
                {
                    stack.Push((children[i], false));
                }

                continue;
            }

            long size = node.OwnFileSize;
            long files = node.OwnFileCount;
            int dirs = children.Length;

            for (int i = 0; i < children.Length; i++)
            {
                DirectoryNode child = children[i];
                size += child._totalSize;
                files += child._totalFileCount;
                dirs += child._totalDirectoryCount;
            }

            node._totalSize = size;
            node._totalFileCount = files;
            node._totalDirectoryCount = dirs;
        }
    }

    public override string ToString() => $"{FullPath} ({SizeFormatter.Format(TotalSize)})";
}
