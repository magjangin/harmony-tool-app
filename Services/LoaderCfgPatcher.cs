using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using HarmonyToolApp.Models;

namespace HarmonyToolApp.Services;

public sealed class LoaderCfgPatcher
{
    private const string BackupPrefix = "Loader.cfg.harmony-backup-";
    private const string BackupSuffix = ".bak";

    private static readonly Regex OverrideLineRegex = new(
        @"^(?<indent>\s*)mono_search_path_override\s*=\s*(?<val>""(?:\\.|[^""\\])*""|'(?:[^']*)')\s*(?<comment>#.*)?$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    public string? ReadMonoSearchPathOverride(string loaderCfgPath)
    {
        if (!File.Exists(loaderCfgPath))
            return null;

        try
        {
            using var fs = new FileStream(loaderCfgPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var sr = new StreamReader(fs, Encoding.UTF8);
            while (sr.ReadLine() is { } line)
            {
                var m = OverrideLineRegex.Match(line);
                if (m.Success)
                    return UnescapeTomlString(m.Groups["val"].Value);
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        catch (RegexMatchTimeoutException) { }

        return null;
    }

    public bool IsPathIncluded(string? overrideValue, string targetRuntimeDir)
    {
        if (string.IsNullOrWhiteSpace(overrideValue) || string.IsNullOrWhiteSpace(targetRuntimeDir))
            return false;

        string normalizedTarget = NormalizePath(targetRuntimeDir);
        var segments = overrideValue.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return segments.Any(s => string.Equals(NormalizePath(s), normalizedTarget, StringComparison.OrdinalIgnoreCase));
    }

    public PatchResult ApplyPatch(string gameDir, string melonRuntimeDir)
    {
        if (string.IsNullOrWhiteSpace(gameDir) || !Directory.Exists(gameDir))
            return new PatchResult(false, "게임 폴더가 존재하지 않습니다.", null, null);

        if (string.IsNullOrWhiteSpace(melonRuntimeDir) || !Directory.Exists(melonRuntimeDir))
            return new PatchResult(false, "MelonLoader 런타임 폴더(net35/net472)를 찾을 수 없습니다.", null, null);

        string userDataDir = Path.Combine(gameDir, "UserData");
        Directory.CreateDirectory(userDataDir);
        string loaderCfgPath = Path.Combine(userDataDir, "Loader.cfg");

        string normalizedTarget = Path.TrimEndingDirectorySeparator(Path.GetFullPath(melonRuntimeDir));

        if (!File.Exists(loaderCfgPath))
        {
            string escaped = EscapeTomlBasicString(normalizedTarget);
            string minimal = $"[unityengine]{Environment.NewLine}mono_search_path_override = \"{escaped}\"{Environment.NewLine}";
            File.WriteAllText(loaderCfgPath, minimal, new UTF8Encoding(false));
            return new PatchResult(true, "UserData/Loader.cfg를 생성하고 mono_search_path_override를 설정했습니다.", null, normalizedTarget);
        }

        // 이미 적용된 파일을 다시 백업하면 "패치된 상태"가 최신 백업이 되어 되돌리기가 통하지 않는다.
        string? currentValue = ReadMonoSearchPathOverride(loaderCfgPath);
        string? firstSegment = currentValue?.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
        if (firstSegment != null && string.Equals(NormalizePath(firstSegment), NormalizePath(normalizedTarget), StringComparison.OrdinalIgnoreCase))
            return new PatchResult(true, "이미 적용되어 있어 바꾸지 않았습니다.", null, currentValue);

        EnsureWritable(loaderCfgPath);

        string originalContent = File.ReadAllText(loaderCfgPath, Encoding.UTF8);
        string lineEnding = originalContent.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var lines = originalContent.Replace("\r\n", "\n").Split('\n').ToList();

        string backupName = $"{BackupPrefix}{DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}{BackupSuffix}";
        string backupPath = Path.Combine(userDataDir, backupName);
        File.Copy(loaderCfgPath, backupPath, overwrite: true);

        bool replaced = false;
        string finalValue = normalizedTarget;

        for (int i = 0; i < lines.Count; i++)
        {
            var m = OverrideLineRegex.Match(lines[i]);
            if (!m.Success) continue;

            string existingRaw = UnescapeTomlString(m.Groups["val"].Value);
            var existingSegments = existingRaw
                .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToList();

            existingSegments.RemoveAll(s => string.Equals(NormalizePath(s), NormalizePath(normalizedTarget), StringComparison.OrdinalIgnoreCase));
            existingSegments.Insert(0, normalizedTarget);

            finalValue = string.Join(";", existingSegments);
            string indent = m.Groups["indent"].Value;
            string comment = m.Groups["comment"].Success ? " " + m.Groups["comment"].Value.Trim() : "";
            lines[i] = $"{indent}mono_search_path_override = \"{EscapeTomlBasicString(finalValue)}\"{comment}";
            replaced = true;
            break;
        }

        if (!replaced)
        {
            int sectionIdx = lines.FindIndex(l => l.Trim().Equals("[unityengine]", StringComparison.OrdinalIgnoreCase));
            string newLine = $"mono_search_path_override = \"{EscapeTomlBasicString(finalValue)}\"";
            if (sectionIdx >= 0)
                lines.Insert(sectionIdx + 1, newLine);
            else
            {
                if (lines.Count > 0 && !string.IsNullOrWhiteSpace(lines[^1]))
                    lines.Add("");
                lines.Add("[unityengine]");
                lines.Add(newLine);
            }
        }

        File.WriteAllText(loaderCfgPath, string.Join(lineEnding, lines), new UTF8Encoding(false));
        return new PatchResult(true, "Loader.cfg 패치가 완료되었습니다.", backupPath, finalValue);
    }

    public PatchResult RemovePatch(string gameDir, string? melonRuntimeDir = null)
    {
        string userDataDir = Path.Combine(gameDir, "UserData");
        string loaderCfgPath = Path.Combine(userDataDir, "Loader.cfg");

        if (!File.Exists(loaderCfgPath))
            return new PatchResult(false, "UserData/Loader.cfg 파일이 존재하지 않습니다.", null, null);

        // 우리 경로만 빼면 되는데 백업 파일로 통째로 되돌리면, 적용한 뒤에 바꾼 다른 설정(콘솔·로그 등)까지 옛 값으로 돌아간다.
        if (!string.IsNullOrWhiteSpace(melonRuntimeDir) && IsPathIncluded(ReadMonoSearchPathOverride(loaderCfgPath), melonRuntimeDir))
            return RemoveOverridePath(loaderCfgPath, melonRuntimeDir);

        // 예전 판이 패치된 상태로 남긴 백업은 건너뛰고, 우리 경로가 없는 가장 최근 백업을 쓴다.
        var latest = GetBackups(gameDir).FirstOrDefault(b =>
            string.IsNullOrWhiteSpace(melonRuntimeDir) || !IsPathIncluded(ReadMonoSearchPathOverride(b.FilePath), melonRuntimeDir));
        if (latest != null)
        {
            EnsureWritable(loaderCfgPath);
            File.Copy(latest.FilePath, loaderCfgPath, overwrite: true);
            string? restoredVal = ReadMonoSearchPathOverride(loaderCfgPath);
            return new PatchResult(true, $"최신 백업({latest.FileName})으로 Loader.cfg를 복원했습니다.", latest.FilePath, restoredVal);
        }

        return RemoveOverridePath(loaderCfgPath, melonRuntimeDir);
    }

    private PatchResult RemoveOverridePath(string loaderCfgPath, string? melonRuntimeDir)
    {
        EnsureWritable(loaderCfgPath);
        string originalContent = File.ReadAllText(loaderCfgPath, Encoding.UTF8);
        string lineEnding = originalContent.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var lines = originalContent.Replace("\r\n", "\n").Split('\n').ToList();

        string updatedVal = "";
        for (int i = 0; i < lines.Count; i++)
        {
            var m = OverrideLineRegex.Match(lines[i]);
            if (!m.Success) continue;

            string existingRaw = UnescapeTomlString(m.Groups["val"].Value);
            if (!string.IsNullOrWhiteSpace(melonRuntimeDir))
            {
                var segments = existingRaw
                    .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Where(s => !string.Equals(NormalizePath(s), NormalizePath(melonRuntimeDir), StringComparison.OrdinalIgnoreCase))
                    .ToList();
                updatedVal = string.Join(";", segments);
            }

            string indent = m.Groups["indent"].Value;
            string comment = m.Groups["comment"].Success ? " " + m.Groups["comment"].Value.Trim() : "";
            lines[i] = $"{indent}mono_search_path_override = \"{EscapeTomlBasicString(updatedVal)}\"{comment}";
            break;
        }

        File.WriteAllText(loaderCfgPath, string.Join(lineEnding, lines), new UTF8Encoding(false));
        return new PatchResult(true, "mono_search_path_override에서 MelonLoader 경로를 제거했습니다.", null, updatedVal);
    }

    public IReadOnlyList<PatchBackupInfo> GetBackups(string gameDir)
    {
        string userDataDir = Path.Combine(gameDir, "UserData");
        if (!Directory.Exists(userDataDir))
            return [];

        return Directory.EnumerateFiles(userDataDir, $"Loader.cfg.*backup*{BackupSuffix}")
            .Select(p => new FileInfo(p))
            .OrderByDescending(f => f.LastWriteTimeUtc)
            .Select(f => new PatchBackupInfo(f.FullName, f.Name, f.LastWriteTime))
            .ToList();
    }

    private static void EnsureWritable(string path)
    {
        var attrs = File.GetAttributes(path);
        if ((attrs & FileAttributes.ReadOnly) != 0)
            File.SetAttributes(path, attrs & ~FileAttributes.ReadOnly);
    }

    private static string EscapeTomlBasicString(string value)
        => value.Replace("\\", "\\\\").Replace("\"", "\\\"");

    private static string UnescapeTomlString(string raw)
    {
        if (raw.Length < 2) return raw;
        if (raw[0] == '\'') return raw[1..^1];
        return raw[1..^1].Replace("\\\\", "\\").Replace("\\\"", "\"");
    }

    private static string NormalizePath(string path)
    {
        try
        {
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path.Trim()));
        }
        catch
        {
            return path.Trim().Replace('/', '\\').TrimEnd('\\');
        }
    }
}
