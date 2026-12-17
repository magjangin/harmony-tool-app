[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

> 本文是韩文 README 的翻译。

# Harmony Tool App (`harmony-tool-app`)

一款离线 Avalonia 桌面工具：当 Unity Mono 游戏（`*_Data/Managed`）内置的 **`0Harmony` / `MonoMod`** 与 **MelonLoader** 附带的 HarmonyX（2.10.x）／MonoMod（22.x）发生版本冲突时，自动检测该冲突，并一键批量补丁、回滚 **`UserData/Loader.cfg` 中的 `mono_search_path_override`**。

（`bcl tool app` 的姊妹工具）

## 主要功能

1. **Steam 库批量扫描与批量自动补丁**
   - 在 `steamapps\common` 文件夹中的所有 Mono 游戏里，自动检测 `0Harmony.dll` / `MonoMod.*.dll` 版本不一致的游戏
   - 只需一个 **「미패치 충돌 게임 일괄 자동 패치」（批量自动修补尚未修补的冲突游戏）** 按钮，即可安全地批量修补所有冲突游戏的 `UserData/Loader.cfg`
2. **单个游戏检查与补丁／回滚**
   - 一目了然地对比游戏 `Managed` 与 `MelonLoader/{net35|net472}` 中 `0Harmony` / `MonoMod` 的版本
   - 补丁前自动创建备份，并支持一键回滚

## 构建与运行

```powershell
dotnet build "HarmonyToolApp.sln" -c Release
dotnet test "HarmonyToolApp.Tests\HarmonyToolApp.Tests.csproj" -c Release --no-build
dotnet run --project "HarmonyToolApp.csproj" -c Release
```
