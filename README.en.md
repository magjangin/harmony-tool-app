[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

> This is a translation of the Korean README.

# Harmony Tool App (`harmony-tool-app`)

An offline Avalonia desktop tool that automatically detects when the **`0Harmony` / `MonoMod`** bundled with a Unity Mono game (`*_Data/Managed`) conflicts in version with the HarmonyX (2.10.x) / MonoMod (22.x) shipped with **MelonLoader**, and batch-patches and rolls back **`mono_search_path_override` in `UserData/Loader.cfg`** in one click.

(A sister tool of `bcl tool app`)

## Key features

1. **Batch scan of the Steam library & batch auto-patch**
   - Automatically detects, across all Mono games in the `steamapps\common` folder, games with mismatched `0Harmony.dll` / `MonoMod.*.dll` versions
   - A single **「미패치 충돌 게임 일괄 자동 패치」 (batch auto-patch unpatched conflicting games)** button safely batch-patches `UserData/Loader.cfg` for every conflicting game
2. **Single-game check & patch/rollback**
   - Compares the `0Harmony` / `MonoMod` versions in the game's `Managed` folder vs. `MelonLoader/{net35|net472}` at a glance
   - Creates an automatic backup before patching and supports one-click rollback

## Build and run

```powershell
dotnet build "HarmonyToolApp.sln" -c Release
dotnet test "HarmonyToolApp.Tests\HarmonyToolApp.Tests.csproj" -c Release --no-build
dotnet run --project "HarmonyToolApp.csproj" -c Release
```
