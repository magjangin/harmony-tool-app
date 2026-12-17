[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

# Harmony Tool App (`harmony-tool-app`)

Unity Mono 게임(`*_Data/Managed`)에 내장된 **`0Harmony` / `MonoMod`** 가 **MelonLoader** 동봉 HarmonyX(2.10.x) / MonoMod(22.x)와 버전 충돌을 일으킬 때 이를 자동 탐지하고, **`UserData/Loader.cfg`의 `mono_search_path_override`** 를 원클릭으로 일괄 패치·롤백해 주는 오프라인 Avalonia 데스크톱 도구입니다.

(`bcl tool app`의 자매 도구)

## 주요 기능

1. **Steam 라이브러리 일괄 스캔 & 일괄 자동 패치**
   - `steamapps\common` 폴더의 모든 Mono 게임에서 `0Harmony.dll` / `MonoMod.*.dll` 버전 불일치 게임을 자동 탐지
   - **「미패치 충돌 게임 일괄 자동 패치」** 버튼 하나로 모든 충돌 게임의 `UserData/Loader.cfg`를 안전하게 일괄 패치
2. **단일 게임 검사 & 패치/롤백**
   - 게임 `Managed` vs `MelonLoader/{net35|net472}`의 `0Harmony` / `MonoMod` 버전을 한눈에 비교
   - 패치 전 자동 백업 생성 및 원클릭 롤백 지원

## 빌드 및 실행

```powershell
dotnet build "HarmonyToolApp.sln" -c Release
dotnet test "HarmonyToolApp.Tests\HarmonyToolApp.Tests.csproj" -c Release --no-build
dotnet run --project "HarmonyToolApp.csproj" -c Release
```
