[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

> この文書は韓国語 README の翻訳です。

# Harmony Tool App (`harmony-tool-app`)

Unity Mono ゲーム（`*_Data/Managed`）に内蔵された **`0Harmony` / `MonoMod`** が、**MelonLoader** に同梱の HarmonyX（2.10.x）／MonoMod（22.x）とバージョン衝突を起こす場合にそれを自動検出し、**`UserData/Loader.cfg` の `mono_search_path_override`** をワンクリックで一括パッチ・ロールバックする、オフラインの Avalonia デスクトップツールです。

（`bcl tool app` の姉妹ツール）

## 主な機能

1. **Steam ライブラリの一括スキャン＆一括自動パッチ**
   - `steamapps\common` フォルダ内のすべての Mono ゲームから、`0Harmony.dll` / `MonoMod.*.dll` のバージョンが一致しないゲームを自動検出
   - **「미패치 충돌 게임 일괄 자동 패치」（未パッチの衝突ゲームを一括自動パッチ）** ボタンひとつで、衝突しているすべてのゲームの `UserData/Loader.cfg` を安全に一括パッチ
2. **単一ゲームの検査＆パッチ／ロールバック**
   - ゲームの `Managed` と `MelonLoader/{net35|net472}` の `0Harmony` / `MonoMod` のバージョンをひと目で比較
   - パッチ前に自動でバックアップを作成し、ワンクリックでのロールバックに対応

## ビルドと実行

```powershell
dotnet build "HarmonyToolApp.sln" -c Release
dotnet test "HarmonyToolApp.Tests\HarmonyToolApp.Tests.csproj" -c Release --no-build
dotnet run --project "HarmonyToolApp.csproj" -c Release
```
