namespace DiskUsage.Core;

/// <summary>
/// 확장자별 크기/개수 누적기. 워커 스레드마다 하나씩 두고 마지막에 합치므로 락이 필요 없다.
///
/// 파일마다 확장자 문자열을 새로 만들면 수백만 개 파일에서 할당 비용이 커지기 때문에,
/// 이미 알고 있는 확장자는 span 비교만으로 찾고 처음 보는 확장자일 때만 문자열을 만든다.
/// </summary>
internal sealed class ExtensionAccumulator
{
    /// <summary>비정상적으로 많은 확장자가 나와도 메모리를 제한한다.</summary>
    private const int MaxTrackedExtensions = 4096;

    /// <summary>이보다 긴 꼬리는 확장자로 보지 않는다(마침표가 든 일반 파일 이름).</summary>
    private const int MaxExtensionLength = 16;

    internal const string OverflowLabel = "(그 외 형식)";

    private int[] _buckets;
    private int[] _next;
    private string[] _names;
    private long[] _sizes;
    private long[] _counts;
    private int _count;

    private long _overflowSize;
    private long _overflowCount;

    public ExtensionAccumulator(int capacity = 128)
    {
        int size = 16;
        while (size < capacity)
        {
            size <<= 1;
        }

        _buckets = new int[size];
        _next = new int[size];
        _names = new string[size];
        _sizes = new long[size];
        _counts = new long[size];
    }

    public int TrackedCount => _count;

    /// <summary>파일 이름에서 확장자만 잘라낸다. 없으면 빈 span.</summary>
    public static ReadOnlySpan<char> GetExtension(ReadOnlySpan<char> fileName)
    {
        for (int i = fileName.Length - 1; i > 0; i--)
        {
            char c = fileName[i];
            if (c == '.')
            {
                int length = fileName.Length - i;
                return length is > 1 and <= MaxExtensionLength ? fileName.Slice(i) : ReadOnlySpan<char>.Empty;
            }

            if (c == '\\' || c == '/')
            {
                break;
            }
        }

        return ReadOnlySpan<char>.Empty;
    }

    public void AddFile(ReadOnlySpan<char> fileName, long size)
    {
        Add(GetExtension(fileName), size);
    }

    public void Add(ReadOnlySpan<char> extension, long size)
    {
        int hash = extension.Length == 0 ? 0 : string.GetHashCode(extension, StringComparison.OrdinalIgnoreCase);
        int bucket = hash & (_buckets.Length - 1);

        for (int i = _buckets[bucket] - 1; i >= 0; i = _next[i] - 1)
        {
            if (extension.Equals(_names[i], StringComparison.OrdinalIgnoreCase))
            {
                _sizes[i] += size;
                _counts[i]++;
                return;
            }
        }

        if (_count >= MaxTrackedExtensions)
        {
            _overflowSize += size;
            _overflowCount++;
            return;
        }

        if (_count == _names.Length)
        {
            Grow();
            bucket = hash & (_buckets.Length - 1);
        }

        int index = _count++;
        _names[index] = extension.Length == 0 ? string.Empty : extension.ToString().ToLowerInvariant();
        _sizes[index] = size;
        _counts[index] = 1;
        _next[index] = _buckets[bucket];
        _buckets[bucket] = index + 1;
    }

    private void Grow()
    {
        int newSize = _names.Length * 2;
        Array.Resize(ref _names, newSize);
        Array.Resize(ref _sizes, newSize);
        Array.Resize(ref _counts, newSize);
        _next = new int[newSize];
        _buckets = new int[newSize];

        for (int i = 0; i < _count; i++)
        {
            int hash = _names[i].Length == 0 ? 0 : string.GetHashCode(_names[i].AsSpan(), StringComparison.OrdinalIgnoreCase);
            int bucket = hash & (_buckets.Length - 1);
            _next[i] = _buckets[bucket];
            _buckets[bucket] = i + 1;
        }
    }

    /// <summary>여러 워커의 누적 결과를 합쳐 크기 내림차순 목록으로 만든다.</summary>
    public static IReadOnlyList<ExtensionStat> Merge(IEnumerable<ExtensionAccumulator?> accumulators)
    {
        var merged = new Dictionary<string, (long Size, long Count)>(StringComparer.OrdinalIgnoreCase);
        long overflowSize = 0;
        long overflowCount = 0;

        foreach (ExtensionAccumulator? accumulator in accumulators)
        {
            if (accumulator is null)
            {
                continue;
            }

            for (int i = 0; i < accumulator._count; i++)
            {
                string name = accumulator._names[i];
                merged.TryGetValue(name, out (long Size, long Count) current);
                merged[name] = (current.Size + accumulator._sizes[i], current.Count + accumulator._counts[i]);
            }

            overflowSize += accumulator._overflowSize;
            overflowCount += accumulator._overflowCount;
        }

        var result = new List<ExtensionStat>(merged.Count + 1);
        foreach (KeyValuePair<string, (long Size, long Count)> pair in merged)
        {
            result.Add(new ExtensionStat(pair.Key, pair.Value.Size, pair.Value.Count));
        }

        if (overflowCount > 0)
        {
            result.Add(new ExtensionStat(OverflowLabel, overflowSize, overflowCount));
        }

        result.Sort(static (a, b) => b.Size.CompareTo(a.Size));
        return result;
    }
}
