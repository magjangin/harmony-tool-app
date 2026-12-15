# harmony-tool-app — 작업자 진입점 (AGENTS.md)

> 최종 갱신: 2026-12-15 (v1.0.0). Unity Mono 게임의 내장 `0Harmony` / `MonoMod` 버전 충돌을 탐지해 `UserData/Loader.cfg`의 `mono_search_path_override`를 자동 일괄 패치·롤백하는 오프라인 Avalonia 앱 (`bcl tool app` 자매 도구).
> **환경·상태:** .NET `net8.0` · Avalonia `12.2.1` · `CommunityToolkit.Mvvm 8.4.1` · `Mono.Cecil 0.11.6` · 테스트 8개 통과(경고 0개) · 실기 검증 완료(`Haste` · `Stacklands` · `LONESTAR` · `SeedHunter` · `One Step From Eden` · `Sephiria`).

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
- [ViewModels/MainWindowViewModel.cs](ViewModels/MainWindowViewModel.cs) & [Views/MainWindow.axaml](Views/MainWindow.axaml):
  - 2개 탭: ① Steam 라이브러리 일괄 스캔 & 일괄 자동 패치(기본 탭) ② 단일 게임 검사 & 패치/롤백.

## 빌드 · 테스트 · 실행

```powershell
dotnet build "HarmonyToolApp.sln" -c Release
dotnet test "HarmonyToolApp.Tests\HarmonyToolApp.Tests.csproj" -c Release --no-build
dotnet run --project "HarmonyToolApp.csproj" -c Release
```

- 실행 파일: `bin\Release\net8.0\HarmonyToolApp.exe`
