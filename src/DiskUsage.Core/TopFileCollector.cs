namespace DiskUsage.Core;

/// <summary>
/// 가장 큰 파일 N개를 유지하는 최소 힙. 워커 스레드마다 하나씩 두고 마지막에 합친다.
/// 파일 이름 문자열은 힙에 들어갈 후보일 때만 만들어 할당을 줄인다.
/// </summary>
internal sealed class TopFileCollector
{
    private readonly int _capacity;
    private readonly List<Item> _heap;

    internal readonly record struct Item(DirectoryNode Directory, string Name, long Size);

    public TopFileCollector(int capacity)
    {
        _capacity = Math.Max(0, capacity);
        _heap = new List<Item>(_capacity);
    }

    public int Count => _heap.Count;

    public IReadOnlyList<Item> Items => _heap;

    /// <summary>이 크기의 파일이 상위 목록에 들어갈 가능성이 있는지 미리 확인한다.</summary>
    public bool WouldAccept(long size)
    {
        if (_capacity == 0)
        {
            return false;
        }

        return _heap.Count < _capacity || size > _heap[0].Size;
    }

    public void Add(DirectoryNode directory, string name, long size)
    {
        if (_capacity == 0)
        {
            return;
        }

        var item = new Item(directory, name, size);

        if (_heap.Count < _capacity)
        {
            _heap.Add(item);
            SiftUp(_heap.Count - 1);
            return;
        }

        if (size <= _heap[0].Size)
        {
            return;
        }

        _heap[0] = item;
        SiftDown(0);
    }

    private void SiftUp(int index)
    {
        while (index > 0)
        {
            int parent = (index - 1) / 2;
            if (_heap[parent].Size <= _heap[index].Size)
            {
                break;
            }

            (_heap[parent], _heap[index]) = (_heap[index], _heap[parent]);
            index = parent;
        }
    }

    private void SiftDown(int index)
    {
        int count = _heap.Count;
        while (true)
        {
            int left = (index * 2) + 1;
            if (left >= count)
            {
                break;
            }

            int smallest = left;
            int right = left + 1;
            if (right < count && _heap[right].Size < _heap[left].Size)
            {
                smallest = right;
            }

            if (_heap[index].Size <= _heap[smallest].Size)
            {
                break;
            }

            (_heap[index], _heap[smallest]) = (_heap[smallest], _heap[index]);
            index = smallest;
        }
    }

    /// <summary>여러 워커의 결과를 합쳐 크기 내림차순 목록으로 만든다.</summary>
    public static IReadOnlyList<FileEntry> Merge(IEnumerable<TopFileCollector> collectors, int count)
    {
        if (count <= 0)
        {
            return Array.Empty<FileEntry>();
        }

        var merged = new List<Item>();
        foreach (TopFileCollector collector in collectors)
        {
            merged.AddRange(collector._heap);
        }

        merged.Sort(static (a, b) => b.Size.CompareTo(a.Size));

        int take = Math.Min(count, merged.Count);
        var result = new List<FileEntry>(take);
        for (int i = 0; i < take; i++)
        {
            Item item = merged[i];
            result.Add(new FileEntry(PathUtil.Combine(item.Directory.FullPath, item.Name), item.Size));
        }

        return result;
    }
}
