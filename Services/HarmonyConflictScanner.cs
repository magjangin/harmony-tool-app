using System.Diagnostics;
using System.Text.RegularExpressions;
using HarmonyToolApp.Models;
using Mono.Cecil;

namespace HarmonyToolApp.Services;

public sealed class HarmonyConflictScanner
{
    private readonly LoaderCfgPatcher _patcher;

    // 0Harmony + MonoMod (HarmonyX runtime engine) only
    private static readonly string[] HarmonyAssemblies =
    [
        "0Harmony.dll",
        "MonoMod.RuntimeDetour.dll",
        "MonoMod.Utils.dll",
        "MonoMod.Backports.dll",
        "MonoMod.ILHelpers.dll"
    ];

    private static readonly Regex RuntimeTypeRegex = new(
        @"Runtime Type:\s*(?<rt>net[0-9]+)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    public HarmonyConflictScanner(LoaderCfgPatcher? patcher = null)
    {
        _patcher = patcher ?? new LoaderCfgPatcher();
    }

    public GameHarmonyReport ScanGame(string gameDir)
    {
        string normalizedDir = Path.TrimEndingDirectorySeparator(Path.GetFullPath(gameDir));
        string gameName = Path.GetFileName(normalizedDir);

        string? managedDir = FindManagedDir(normalizedDir);
        bool isMonoGame = managedDir != null && !File.Exists(Path.Combine(normalizedDir, "GameAssembly.dll"));

        string melonDir = Path.Combine(normalizedDir, "MelonLoader");
        bool hasMelonLoader = Directory.Exists(melonDir) && File.Exists(Path.Combine(normalizedDir, "version.dll"));

        string latestLogPath = Path.Combine(melonDir, "Latest.log");
        var (runtimeName, runtimeDir) = ResolveMelonRuntime(melonDir, latestLogPath);

        string loaderCfgPath = Path.Combine(normalizedDir, "UserData", "Loader.cfg");
        string? currentOverride = _patcher.ReadMonoSearchPathOverride(loaderCfgPath);
        bool isAlreadyPatched = runtimeDir != null && _patcher.IsPathIncluded(currentOverride, runtimeDir);

        var conflicts = new List<HarmonyConflict>();

        if (isMonoGame && managedDir != null)
        {
            foreach (var fileName in HarmonyAssemblies)
            {
                string gameDllPath = Path.Combine(managedDir, fileName);
                if (!File.Exists(gameDllPath))
                    continue;

                string gameVer = ReadAssemblyVersion(gameDllPath);
                string asmName = Path.GetFileNameWithoutExtension(fileName);

                if (runtimeDir != null)
                {
                    string melonDllPath = Path.Combine(runtimeDir, fileName);
                    if (!File.Exists(melonDllPath))
                        continue;

                    string melonVer = ReadAssemblyVersion(melonDllPath);
                    bool majorMismatch = HasMajorMismatch(gameVer, melonVer);
                    bool versionDiffers = !string.Equals(gameVer, melonVer, StringComparison.OrdinalIgnoreCase);

                    ConflictSeverity severity;
                    string reason;

                    if (fileName.Equals("0Harmony.dll", StringComparison.OrdinalIgnoreCase) && versionDiffers)
                    {
                        severity = ConflictSeverity.Critical;
                        reason = $"0Harmony 버전 불일치 (게임 {gameVer} vs MelonLoader HarmonyX {melonVer})";
                    }
                    else if (majorMismatch)
                    {
                        severity = ConflictSeverity.Critical;
                        reason = $"메이저 버전 불일치 (게임 {gameVer} vs MelonLoader {melonVer})";
                    }
                    else if (versionDiffers)
                    {
                        severity = ConflictSeverity.Warning;
                        reason = $"버전 차이 (게임 {gameVer} vs MelonLoader {melonVer})";
                    }
                    else
                    {
                        severity = ConflictSeverity.Info;
                        reason = $"동일 버전 ({gameVer}) 중복";
                    }

                    conflicts.Add(new HarmonyConflict(fileName, asmName, gameVer, melonVer, severity, reason));
                }
                else
                {
                    conflicts.Add(new HarmonyConflict(
                        fileName,
                        asmName,
                        gameVer,
                        "(미설치)",
                        ConflictSeverity.Critical,
                        $"게임 Managed에 {asmName} ({gameVer}) 내장 — MelonLoader 설치 시 충돌 예상"));
                }
            }
        }

        conflicts.Sort((a, b) =>
        {
            int sev = b.Severity.CompareTo(a.Severity);
            return sev != 0 ? sev : string.Compare(a.AssemblyName, b.AssemblyName, StringComparison.OrdinalIgnoreCase);
        });

        return new GameHarmonyReport(
            gameName,
            normalizedDir,
            managedDir,
            isMonoGame,
            hasMelonLoader,
            runtimeDir,
            runtimeName,
            currentOverride,
            isAlreadyPatched,
            conflicts);
    }

    public async Task<IReadOnlyList<GameHarmonyReport>> ScanLibraryAsync(
        string libraryCommonDir,
        IProgress<(int Done, int Total, string CurrentGame)>? progress = null,
        CancellationToken ct = default)
    {
        if (!Directory.Exists(libraryCommonDir))
            return [];

        var subDirs = Directory.GetDirectories(libraryCommonDir);
        var reports = new GameHarmonyReport[subDirs.Length];
        int done = 0;
        var gate = new object();

        // 게임마다 DLL 여러 개를 여는 디스크 작업이라 함께 읽되, 하드디스크가 버티도록 6개까지만 돌린다.
        var parallel = new ParallelOptions
        {
            MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount, 2, 6),
            CancellationToken = ct
        };
        await Task.Run(() => Parallel.For(0, subDirs.Length, parallel, i =>
        {
            reports[i] = ScanGame(subDirs[i]);
            // 세는 것과 알리는 것을 묶어야 진행률이 뒤로 가지 않는다.
            lock (gate) progress?.Report((++done, subDirs.Length, Path.GetFileName(subDirs[i])));
        }), ct);

        return reports
            .Where(r => r.IsMonoGame)
            .OrderByDescending(r => r.HighestSeverity)
            .ThenBy(r => r.IsAlreadyPatched)
            .ThenByDescending(r => r.HasMelonLoader)
            .ThenBy(r => r.GameName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static IReadOnlyList<string> DiscoverSteamCommonDirs()
    {
        var candidates = new[]
        {
            @"H:\steam\steamapps\common",
            @"C:\Program Files (x86)\Steam\steamapps\common",
            @"C:\Steam\steamapps\common",
            @"D:\Steam\steamapps\common",
            @"D:\SteamLibrary\steamapps\common",
            @"E:\SteamLibrary\steamapps\common",
            @"G:\SteamLibrary\steamapps\common"
        };

        return candidates
            .Where(Directory.Exists)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static string? FindManagedDir(string gameDir)
    {
        try
        {
            foreach (var dataDir in Directory.EnumerateDirectories(gameDir, "*_Data"))
            {
                string managed = Path.Combine(dataDir, "Managed");
                if (Directory.Exists(managed))
                    return managed;
            }
        }
        catch { }
        return null;
    }

    private static (string? RuntimeName, string? RuntimeDir) ResolveMelonRuntime(string melonDir, string latestLogPath)
    {
        if (!Directory.Exists(melonDir))
            return (null, null);

        if (File.Exists(latestLogPath))
        {
            try
            {
                using var fs = new FileStream(latestLogPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var sr = new StreamReader(fs);
                var buf = new char[65536];
                var read = sr.ReadBlock(buf, 0, buf.Length);
                var m = RuntimeTypeRegex.Match(new string(buf, 0, read));
                if (m.Success)
                {
                    string rt = m.Groups["rt"].Value;
                    string candidate = Path.Combine(melonDir, rt);
                    if (Directory.Exists(candidate))
                        return (rt, candidate);
                }
            }
            catch { }
        }

        string net35 = Path.Combine(melonDir, "net35");
        if (Directory.Exists(net35))
            return ("net35", net35);

        string net472 = Path.Combine(melonDir, "net472");
        if (Directory.Exists(net472))
            return ("net472", net472);

        return (null, null);
    }

    private static string ReadAssemblyVersion(string dllPath)
    {
        try
        {
            using var asm = AssemblyDefinition.ReadAssembly(dllPath, new ReaderParameters { ReadSymbols = false });
            if (asm.Name.Version != null)
                return asm.Name.Version.ToString();
        }
        catch { }

        try
        {
            var fvi = FileVersionInfo.GetVersionInfo(dllPath);
            if (!string.IsNullOrWhiteSpace(fvi.FileVersion))
                return fvi.FileVersion;
        }
        catch { }

        return "?";
    }

    private static bool HasMajorMismatch(string v1, string v2)
    {
        if (Version.TryParse(NormalizeVersion(v1), out var ver1)
            && Version.TryParse(NormalizeVersion(v2), out var ver2))
        {
            return ver1.Major != ver2.Major;
        }
        return !string.Equals(v1, v2, StringComparison.OrdinalIgnoreCase);
    }

    private static string NormalizeVersion(string v)
    {
        int plus = v.IndexOf('+');
        if (plus >= 0) v = v[..plus];
        int dash = v.IndexOf('-');
        if (dash >= 0) v = v[..dash];
        return v.Trim();
    }
}
