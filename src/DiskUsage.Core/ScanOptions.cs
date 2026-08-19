namespace DiskUsage.Core;

public sealed class ScanOptions
{
    /// <summary>디스크 열거는 I/O 대기가 대부분이라 코어 수보다 많은 스레드가 유리하다.</summary>
    public static int DefaultThreadCount => Math.Clamp(Environment.ProcessorCount * 2, 4, 32);

    private int _threadCount = DefaultThreadCount;
    private int _topFileCount = 100;

    public int ThreadCount
    {
        get => _threadCount;
        set => _threadCount = Math.Clamp(value, 1, 128);
    }

    /// <summary>정션/심볼릭 링크를 따라갈지 여부. 기본값 false(무한 루프·중복 집계 방지).</summary>
    public bool FollowReparsePoints { get; set; }

    /// <summary>true 이면 논리 크기 대신 클러스터 단위로 올림한 디스크 점유 크기를 사용한다.</summary>
    public bool UseAllocationSize { get; set; }

    /// <summary>숨김/시스템 항목 포함 여부.</summary>
    public bool IncludeHiddenAndSystem { get; set; } = true;

    /// <summary>가장 큰 파일을 몇 개까지 수집할지. 0 이면 수집하지 않는다.</summary>
    public int TopFileCount
    {
        get => _topFileCount;
        set => _topFileCount = Math.Clamp(value, 0, 10000);
    }

    /// <summary>확장자(파일 형식)별 합계를 모을지 여부. 파이 차트의 "파일 형식" 화면에서 쓴다.</summary>
    public bool CollectExtensionStats { get; set; } = true;

    /// <summary>
    /// 안전 장치. 이 깊이를 넘는 하위 폴더는 더 내려가지 않는다.
    /// 실제 Windows 경로가 이만큼 깊어질 일은 없고, 예기치 못한 순환이 생겨도 스캔이 끝나도록 보장한다.
    /// </summary>
    public int MaxDepth { get; set; } = 512;

    /// <summary>진행률 보고 주기(밀리초).</summary>
    public int ProgressIntervalMs { get; set; } = 200;

    /// <summary>보관할 오류 항목의 최대 개수(개수 자체는 전부 센다).</summary>
    public int MaxStoredErrors { get; set; } = 1000;

    public ScanOptions Clone() => (ScanOptions)MemberwiseClone();
}
