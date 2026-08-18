# 디스크 사용량 분석기 (Windows)

디스크 전체를 훑어서 **폴더별 용량**을 빠르게 계산하는 Windows 클라이언트 프로그램입니다.
멀티스레드로 디렉터리를 병렬 열거해 NVMe/SSD에서 수백만 개 파일도 짧은 시간에 집계합니다.

- **GUI**: `DiskUsageAnalyzer.exe` (WPF) — 폴더 트리, 큰 폴더/파일 순위, CSV 내보내기
- **CLI**: `diskusage.exe` — 스크립트·원격 점검용 콘솔 버전

## 화면 구성 (GUI)

| 영역 | 설명 |
| --- | --- |
| 대상 경로 | 드라이브 목록에서 고르거나 직접 입력/찾아보기 (`C:\`, `D:\Data`, `\\server\share` 모두 가능) |
| 옵션 | 스레드 수, 디스크 점유 크기, 숨김/시스템 포함, 링크 추적 |
| 진행 상황 | 스캔한 폴더/파일 수, 누적 용량, 초당 폴더 처리량, 현재 경로 |
| 폴더 트리 | 크기 내림차순 정렬 + 부모 대비 비율 막대 |
| 큰 폴더 순위 | 전체에서 가장 큰 폴더 200개 |
| 큰 파일 순위 | 가장 큰 파일 200개 |
| 읽지 못한 경로 | 권한 부족 등으로 열지 못한 폴더 목록 |

단축키: `F5` 스캔 시작, `Esc` 취소. 목록에서 오른쪽 클릭 → *탐색기에서 열기* / *경로 복사*.

## 빌드

.NET 8 SDK가 필요합니다. Windows에서:

```powershell
git clone https://github.com/noainred/WINDOWS_DIskusage.git
cd WINDOWS_DIskusage
./build.ps1
```

결과물:

```
publish/gui/DiskUsageAnalyzer.exe   # GUI
publish/cli/diskusage.exe           # CLI
```

`./build.ps1 -SelfContained` 로 빌드하면 .NET 런타임이 설치되지 않은 PC에서도 실행됩니다.

Visual Studio 를 쓴다면 `DiskUsage.sln` 을 열고 `DiskUsage.App` 을 시작 프로젝트로 지정하면 됩니다.

## CLI 사용법

```
diskusage <경로> [옵션]

  -t, --threads <N>   워커 스레드 수 (기본: 논리 코어 수 x 2, 최대 32)
  -d, --depth <N>     출력할 폴더 트리 깊이 (기본: 2)
  -n, --top <N>       각 단계에서 보여줄 상위 항목 수 (기본: 15)
      --csv <파일>    결과를 CSV로 저장
      --alloc         논리 크기 대신 디스크 점유 크기(클러스터 올림) 사용
      --follow-links  정션/심볼릭 링크를 따라감
      --skip-hidden   숨김/시스템 항목 제외
  -q, --quiet         진행률 표시 끄기
```

예시:

```powershell
diskusage C:\ -t 24 -d 3
diskusage "D:\Projects" --csv result.csv --depth 4
```

## 빠른 이유 (동작 방식)

1. **Win32 열거 API 직접 호출**
   `FindFirstFileEx` 를 `FindExInfoBasic` + `FIND_FIRST_EX_LARGE_FETCH` 로 호출합니다.
   8.3 단축 이름 조회를 생략하고 커널이 한 번에 더 많은 항목을 반환하므로,
   `Directory.EnumerateFileSystemEntries` 보다 호출 횟수와 할당이 줄어듭니다.
   파일 크기는 열거 결과(`WIN32_FIND_DATA`)에 이미 들어 있어 파일마다 별도 조회를 하지 않습니다.

2. **작업 훔치기식 병렬 스캔**
   처리할 폴더를 공유 스택(`ConcurrentStack`)에 넣고 N개의 워커 스레드가 나눠 가져갑니다.
   LIFO 라서 깊이 우선에 가깝게 진행되어 대기 큐가 짧게 유지되고 캐시 지역성도 좋습니다.
   디스크 열거는 대기 시간이 큰 작업이라 기본 스레드 수를 **논리 코어 수 x 2**(최대 32)로 잡습니다.

3. **락 없는 합계 누적**
   폴더 하나의 열거가 끝나면 `Interlocked` 로 부모 방향으로 크기를 올립니다.
   남은 자식 수 카운터로 완료를 판정하므로 트리 전체에 락이 필요 없고,
   스캔 도중에도 진행 중 합계를 읽을 수 있습니다.

4. **취소·오류에 강함**
   접근 거부된 폴더는 건너뛰고 목록에 남깁니다. 취소하면 그 시점까지의 결과를 다시 계산해
   일관된 트리를 보여줍니다.

## 알아두면 좋은 점

- **긴 경로**: `\\?\` 접두사를 붙여 260자 제한 없이 열거합니다.
- **정션/심볼릭 링크**: 기본적으로 따라가지 않습니다. 무한 루프와 중복 집계를 막기 위해서이며,
  링크 폴더는 트리에 `[링크]` 로 표시됩니다.
- **권한**: `C:\` 전체를 스캔하면 `System Volume Information` 처럼 관리자만 열 수 있는 폴더가 있습니다.
  GUI의 *관리자 권한으로 다시 실행* 버튼을 쓰면 대부분 해결됩니다.
- **크기 기준**: 기본값은 논리 파일 크기입니다. *디스크 점유 크기* 옵션을 켜면 클러스터 단위로 올림해
  탐색기의 "디스크 할당 크기"에 가까운 값을 냅니다(압축/스파스 파일은 근사값).
- **하드링크**: 같은 데이터를 가리키는 하드링크는 각 경로에서 따로 계산됩니다(WinSxS 등에서 합계가 커 보일 수 있음).

## 프로젝트 구조

```
src/DiskUsage.Core/   스캔 엔진 (P/Invoke, 병렬 스캐너, CSV 내보내기)
src/DiskUsage.App/    WPF GUI
src/DiskUsage.Cli/    콘솔 버전
tests/DiskUsage.Tests/ 스캔 정확도·헬퍼 단위 테스트 (xUnit)
```

## 테스트

```powershell
dotnet test
```

임시 폴더에 알려진 크기의 트리를 만들어 합계, 하위 롤업, 상위 파일 목록, 취소, CSV 내보내기를 검증합니다.
GitHub Actions(`.github/workflows/build.yml`)에서 windows-latest 러너로 빌드·테스트·게시까지 자동 수행합니다.

## 요구 사항

- Windows 10 이상 (x64)
- .NET 8 데스크톱 런타임 (자체 포함 빌드를 쓰면 불필요)
