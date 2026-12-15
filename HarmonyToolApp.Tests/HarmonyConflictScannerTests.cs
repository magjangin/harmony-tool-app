using HarmonyToolApp.Models;
using HarmonyToolApp.Services;

namespace HarmonyToolApp.Tests;

public sealed class HarmonyConflictScannerTests
{
    [Fact]
    public void ScanHaste_IfInstalled_DetectsMonoModConflict()
    {
        const string hasteDir = @"H:\steam\steamapps\common\Haste";
        if (!Directory.Exists(hasteDir)) return;

        var scanner = new HarmonyConflictScanner();
        var report = scanner.ScanGame(hasteDir);

        Assert.True(report.IsMonoGame);
        Assert.True(report.HasMelonLoader);
        Assert.True(report.IsAlreadyPatched);
        Assert.Contains(report.Conflicts, c =>
            c.AssemblyName.Equals("MonoMod.RuntimeDetour", StringComparison.OrdinalIgnoreCase)
            && c.Severity == ConflictSeverity.Critical);
    }

    [Fact]
    public void ScanLonestar_IfInstalled_DetectsHarmony2xConflictAsCritical()
    {
        const string lonestarDir = @"H:\steam\steamapps\common\LONESTAR";
        if (!Directory.Exists(lonestarDir)) return;

        var scanner = new HarmonyConflictScanner();
        var report = scanner.ScanGame(lonestarDir);

        Assert.True(report.IsMonoGame);
        Assert.True(report.IsAlreadyPatched);
        Assert.Contains(report.Conflicts, c =>
            c.AssemblyName.Equals("0Harmony", StringComparison.OrdinalIgnoreCase)
            && c.Severity == ConflictSeverity.Critical);
    }

    [Fact]
    public void ScanBesiege_IfInstalled_DoesNotFalsePositiveOnMonoCecil()
    {
        const string besiegeDir = @"H:\steam\steamapps\common\Besiege";
        if (!Directory.Exists(besiegeDir)) return;

        var scanner = new HarmonyConflictScanner();
        var report = scanner.ScanGame(besiegeDir);

        Assert.False(report.NeedsPatch);
    }
}
