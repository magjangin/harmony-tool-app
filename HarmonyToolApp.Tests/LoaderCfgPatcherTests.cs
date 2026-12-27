using System.Globalization;
using HarmonyToolApp.Services;

namespace HarmonyToolApp.Tests;

public sealed class LoaderCfgPatcherTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _runtimeDir;
    private readonly LoaderCfgPatcher _patcher = new();

    public LoaderCfgPatcherTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "harmony-tool-test-" + Guid.NewGuid().ToString("N"));
        _runtimeDir = Path.Combine(_tempDir, "MelonLoader", "net35");
        Directory.CreateDirectory(_runtimeDir);
        Directory.CreateDirectory(Path.Combine(_tempDir, "UserData"));
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
            {
                foreach (var f in Directory.EnumerateFiles(_tempDir, "*", SearchOption.AllDirectories))
                    File.SetAttributes(f, FileAttributes.Normal);
                Directory.Delete(_tempDir, recursive: true);
            }
        }
        catch { }
    }

    [Fact]
    public void ApplyPatch_UpdatesEmptyOverride_PreservesComments_AndCreatesBackup()
    {
        string cfgPath = Path.Combine(_tempDir, "UserData", "Loader.cfg");
        const string original = """
            [loader]
            disable = false

            [unityengine]
            # comment line
            mono_search_path_override = ""
            force_regeneration = false
            """;
        File.WriteAllText(cfgPath, original);

        var res = _patcher.ApplyPatch(_tempDir, _runtimeDir);

        Assert.True(res.Success);
        Assert.NotNull(res.BackupPath);
        Assert.True(File.Exists(res.BackupPath!));
        Assert.True(_patcher.IsPathIncluded(_patcher.ReadMonoSearchPathOverride(cfgPath), _runtimeDir));

        string newContent = File.ReadAllText(cfgPath);
        Assert.Contains("# comment line", newContent);
        Assert.Contains("force_regeneration = false", newContent);
    }

    [Fact]
    public void ApplyPatch_PreservesExistingPaths_AndIsIdempotent()
    {
        string cfgPath = Path.Combine(_tempDir, "UserData", "Loader.cfg");
        File.WriteAllText(cfgPath, "[unityengine]\nmono_search_path_override = \"C:\\\\CustomLibs\"\n");

        var first = _patcher.ApplyPatch(_tempDir, _runtimeDir);
        Assert.True(first.Success);
        Assert.Equal($"{_runtimeDir};C:\\CustomLibs", first.UpdatedValue);

        var second = _patcher.ApplyPatch(_tempDir, _runtimeDir);
        Assert.True(second.Success);
        Assert.Equal($"{_runtimeDir};C:\\CustomLibs", second.UpdatedValue);
    }

    [Fact]
    public void RemovePatch_RestoresLatestBackup()
    {
        string cfgPath = Path.Combine(_tempDir, "UserData", "Loader.cfg");
        File.WriteAllText(cfgPath, "[unityengine]\nmono_search_path_override = \"\"\n");

        var apply = _patcher.ApplyPatch(_tempDir, _runtimeDir);
        Assert.True(apply.Success);

        var rollback = _patcher.RemovePatch(_tempDir, _runtimeDir);
        Assert.True(rollback.Success);
        Assert.Equal("", _patcher.ReadMonoSearchPathOverride(cfgPath));
    }

    [Fact]
    public void RemovePatch_AfterApplyingTwice_RestoresTheUnpatchedState()
    {
        string cfgPath = Path.Combine(_tempDir, "UserData", "Loader.cfg");
        File.WriteAllText(cfgPath, "[unityengine]\nmono_search_path_override = \"C:\\\\CustomLibs\"\n");

        _patcher.ApplyPatch(_tempDir, _runtimeDir);
        _patcher.ApplyPatch(_tempDir, _runtimeDir);
        Assert.Single(_patcher.GetBackups(_tempDir));

        _patcher.RemovePatch(_tempDir, _runtimeDir);
        Assert.Equal("C:\\CustomLibs", _patcher.ReadMonoSearchPathOverride(cfgPath));
    }

    [Fact]
    public void RemovePatch_KeepsSettingsChangedAfterApplying()
    {
        string cfgPath = Path.Combine(_tempDir, "UserData", "Loader.cfg");
        File.WriteAllText(cfgPath, "[console]\nhide_console = false\n\n[unityengine]\nmono_search_path_override = \"C:\\\\CustomLibs\"\n");
        _patcher.ApplyPatch(_tempDir, _runtimeDir);
        File.WriteAllText(cfgPath, File.ReadAllText(cfgPath).Replace("hide_console = false", "hide_console = true"));

        Assert.True(_patcher.RemovePatch(_tempDir, _runtimeDir).Success);
        Assert.Equal("[console]\nhide_console = true\n\n[unityengine]\nmono_search_path_override = \"C:\\\\CustomLibs\"\n", File.ReadAllText(cfgPath));
    }

    [Fact]
    public void RemovePatch_SkipsBackupsThatAlreadyContainThePatch()
    {
        string cfgPath = Path.Combine(_tempDir, "UserData", "Loader.cfg");
        File.WriteAllText(cfgPath, "[unityengine]\nmono_search_path_override = \"\"\n");
        _patcher.ApplyPatch(_tempDir, _runtimeDir);

        string stale = cfgPath + ".harmony-backup-29990101-000000.bak";
        File.Copy(cfgPath, stale);
        File.SetLastWriteTimeUtc(stale, DateTime.UtcNow.AddMinutes(1));

        _patcher.RemovePatch(_tempDir, _runtimeDir);
        Assert.Equal("", _patcher.ReadMonoSearchPathOverride(cfgPath));
    }

    [Fact]
    public void ApplyPatch_HandlesReadOnlyLoaderCfg()
    {
        string cfgPath = Path.Combine(_tempDir, "UserData", "Loader.cfg");
        File.WriteAllText(cfgPath, "[unityengine]\nmono_search_path_override = \"\"\n");
        File.SetAttributes(cfgPath, FileAttributes.ReadOnly);

        var res = _patcher.ApplyPatch(_tempDir, _runtimeDir);
        Assert.True(res.Success);
        Assert.True(_patcher.IsPathIncluded(_patcher.ReadMonoSearchPathOverride(cfgPath), _runtimeDir));
    }

    [Fact]
    public void ApplyPatch_CreatesMinimalLoaderCfg_WhenMissing()
    {
        var res = _patcher.ApplyPatch(_tempDir, _runtimeDir);
        Assert.True(res.Success);

        string cfgPath = Path.Combine(_tempDir, "UserData", "Loader.cfg");
        Assert.True(File.Exists(cfgPath));
        Assert.True(_patcher.IsPathIncluded(_patcher.ReadMonoSearchPathOverride(cfgPath), _runtimeDir));
    }

    [Fact]
    public void ReadMonoSearchPathOverride_MalformedLongBackslashLine_ReturnsNullWithoutHanging()
    {
        string cfgPath = Path.Combine(_tempDir, "UserData", "Loader.cfg");
        string malformed = "[unityengine]\nmono_search_path_override = \"" + new string('\\', 50000) + "\n";
        File.WriteAllText(cfgPath, malformed);

        var sw = System.Diagnostics.Stopwatch.StartNew();
        string? value = _patcher.ReadMonoSearchPathOverride(cfgPath);
        sw.Stop();

        Assert.Null(value);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(2));
    }

    [Fact]
    public void ApplyPatch_BackupNameUsesInvariantGregorianYear()
    {
        string cfgPath = Path.Combine(_tempDir, "UserData", "Loader.cfg");
        File.WriteAllText(cfgPath, "[unityengine]\nmono_search_path_override = \"\"\n");

        var originalCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("th-TH");
            var res = _patcher.ApplyPatch(_tempDir, _runtimeDir);

            Assert.True(res.Success);
            Assert.NotNull(res.BackupPath);
            string expectedYear = DateTime.Now.ToString("yyyy", CultureInfo.InvariantCulture);
            Assert.Contains($"harmony-backup-{expectedYear}", Path.GetFileName(res.BackupPath!));
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
        }
    }
}
