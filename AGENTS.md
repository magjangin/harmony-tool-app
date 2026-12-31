# harmony-tool-app — 작업자 진입점 (AGENTS.md)

> 최종 갱신: 2026-12-26 (v1.0.0 이후 수정 포함). Unity Mono 게임의 내장 `0Harmony` / `MonoMod` 버전 충돌을 탐지해 `UserData/Loader.cfg`의 `mono_search_path_override`를 자동 일괄 패치·롤백하는 오프라인 Avalonia 앱 (`bcl tool app` 자매 도구).
> **환경·상태:** .NET `net8.0` · Avalonia `12.2.2` · `CommunityToolkit.Mvvm 8.4.2` · `Mono.Cecil 0.11.6` · 테스트 13개 통과(경고 0개) · 실기 검증 완료(`Haste` · `Stacklands` · `LONESTAR` · `SeedHunter` · `One Step From Eden` · `Sephiria`).

## 배경 및 설계 의도 (Rationale)

- Steam 라이브러리 770개 Mono 게임 실측 결과, MelonLoader 부팅/패칭 충돌의 핵심 원인은 게임 `*_Data/Managed/`에 내장된 **`0Harmony.dll`**(바닐라 Lib.Harmony 1.x/2.x vs MelonLoader HarmonyX 2.10.2)과 **`MonoMod.*`**(v21/v25 vs MelonLoader v22)의 버전 불일치다.
- 로그 진단·`Mono.Cecil`/`Newtonsoft.Json` 잡음은 제거하고 **`0Harmony` + `MonoMod` 버전 비교 및 일괄 자동 패치**에만 집중하도록 단순화했다.
- `UserData/Loader.cfg`의 `mono_search_path_override`에 MelonLoader 런타임 폴더(`MelonLoader\net35` 또는 `net472`)를 최우선 등록해 게임 원본 파일을 건드리지 않고 충돌을 해소한다.

## 핵심 모듈 구조

- [Models/HarmonyModels.cs](Models/HarmonyModels.cs): `HarmonyConflict`, `GameHarmonyReport`, `PatchResult`, `PatchBackupInfo`
- [Services/HarmonyConflictScanner.cs](Services/HarmonyConflictScanner.cs):
  - `0Harmony.dll`, `MonoMod.RuntimeDetour.dll`, `MonoMod.Utils.dll`, `MonoMod.Backports.dll`, `MonoMod.ILHelpers.dll` 5종만 `Mono.Cecil`로 비잠금 버전 비교.
  - `0Harmony.dll`은 메이저 버전이 같아도(예: 바닐라 2.2.2 vs HarmonyX 2.10.2) 버전이 다르면 `Critical`로 분류.
- [Services/LoaderCfgPatcher.cs](Services/LoaderCfgPatcher.cs):
  - `ReadOnly` 해제 → 타임스탬프 백업(`Loader.cfg.harmony-backup-yyyyMMdd-HHmmss.bak`) → 기존 `;` 경로 유지 + MelonLoader 런타임 경로 선두 멱등 삽입 → 원클릭 롤백.
  - **이미 적용된 파일은 다시 백업하지 않는다.** 두 번 적용하면 "패치된 상태"가 최신 백업이 되어 되돌리기가 통하지 않았다. 예전 판이 남긴 그런 백업은 롤백할 때 건너뛴다.
  - **해제는 백업으로 되돌리지 않고 우리 경로만 뺀다**(2026-12-27). 백업을 통째로 덮으면 적용한 뒤에 바꾼 콘솔·로그 설정까지 옛 값으로 돌아갔다. 백업은 우리 경로를 찾지 못할 때만 쓴다.
  - 일괄 패치는 한 게임의 파일 오류(게임 실행 중 등)를 실패로 세고 나머지를 계속한다.
- [ViewModels/MainWindowViewModel.cs](ViewModels/MainWindowViewModel.cs) & [Views/MainWindow.axaml](Views/MainWindow.axaml):
  - 2개 탭: ① 설치된 게임 모두 보기(일괄 스캔·자동 패치, 기본 탭) ② 게임 하나만 보기(검사·패치·롤백).

## 빌드 · 테스트 · 실행

```powershell
dotnet build "HarmonyToolApp.sln" -c Release
dotnet test "HarmonyToolApp.Tests\HarmonyToolApp.Tests.csproj" -c Release --no-build
dotnet run --project "HarmonyToolApp.csproj" -c Release
```

- 실행 파일: `bin\Release\net8.0\HarmonyToolApp.exe`

## 화면 모양 (2026-12-23)

- 탭 이름: "설치된 게임 모두 보기"(예전 Steam 라이브러리 일괄 스캔 & 패치), "게임 하나만 보기"(예전 단일 게임 검사 & 패치).
- `Styles/Hwa.axaml`은 도구 31곳이 함께 쓰는 공통 모양이다(버튼·탭 크기, 카드, 순서 번호, 빈 목록 안내). **이 저장소에서만 고치지 말 것.** 이 도구에만 필요한 모양은 `App.axaml`이나 화면 파일에 둔다. 강조색과 바탕색은 `App.axaml`의 `FluentTheme.Palettes`에 있다.
- 빈 목록에는 다음에 할 일을 적는다(`StackPanel Classes="empty"`). 목록 항목 수 바인딩은 `IsVisible="{Binding !#목록이름.ItemCount}"`.
- 화면 확인은 Avalonia.Headless로 실제 앱을 창 없이 띄워 그림으로 뽑아서 했다(어두운 테마). 마우스로 직접 눌러 보는 실기는 하지 않았다.

## 성능 (2026-12-30)

- `ScanLibraryAsync`는 게임을 최대 6개씩 함께 검사한다. 결과 순서는 예전과 같고, 진행률 숫자는 뒤로 가지 않는다.
- 진행률은 `Services/LatestProgress.cs`로 보낸다. `Progress<T>`는 보고마다 화면 작업을 하나씩 쌓아 창이 밀린다. 이쪽은 마지막 값만 보낸다.
- 일괄 패치는 `Loader.cfg` 백업과 쓰기가 있어 병렬로 바꾸지 않았다.
- 확인한 것은 빌드와 단위 테스트까지다. 실제 창에서 눌러 보지는 않았다.
- **2026-12-31:** `FilteredLibraryGames`/`CurrentConflicts`/`CurrentBackups`를 단건 `.Add()` 대신 일괄 할당으로 바꿨고, `CanBatchPatch`·`CanApplyPatch`·`CanRollback` 및 `RunPatchAsync`에 `IsScanningLibrary`/`IsBusy` 중복 클릭 방지를 추가했으며, `BatchApplyPatchAsync`의 `_allLibraryReports` 갱신을 UI 스레드로 분리하고 `MainWindow` 폴더 선택 콜백에 `_isClosed` 가드를 보강했다(Release 빌드 경고 0, 테스트 26/26 통과).
