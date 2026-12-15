namespace HarmonyToolApp.Models;

public enum ConflictSeverity
{
    None = 0,
    Info = 1,
    Warning = 2,
    Critical = 3
}

public sealed record HarmonyConflict(
    string FileName,
    string AssemblyName,
    string GameAssemblyVersion,
    string MelonAssemblyVersion,
    ConflictSeverity Severity,
    string Reason)
{
    public string SeverityBadge => Severity switch
    {
        ConflictSeverity.Critical => "충돌",
        ConflictSeverity.Warning => "주의",
        ConflictSeverity.Info => "동일",
        _ => "정상"
    };
}

public sealed record GameHarmonyReport(
    string GameName,
    string GameDir,
    string? ManagedDir,
    bool IsMonoGame,
    bool HasMelonLoader,
    string? MelonRuntimeDir,
    string? MelonRuntimeName,
    string? CurrentMonoSearchPathOverride,
    bool IsAlreadyPatched,
    IReadOnlyList<HarmonyConflict> Conflicts)
{
    public ConflictSeverity HighestSeverity => Conflicts.Count == 0
        ? ConflictSeverity.None
        : Conflicts.Max(c => c.Severity);

    public bool NeedsPatch => HighestSeverity >= ConflictSeverity.Warning;

    public string StatusText
    {
        get
        {
            if (!IsMonoGame) return "Mono 게임 아님";
            if (IsAlreadyPatched) return "패치 완료";
            if (HighestSeverity == ConflictSeverity.Critical)
                return HasMelonLoader ? "충돌 (패치 필요)" : "ML 설치 시 충돌 예상";
            if (HighestSeverity == ConflictSeverity.Warning)
                return HasMelonLoader ? "버전 차이 (패치 권장)" : "잠재적 충돌";
            return "충돌 없음";
        }
    }

    public string ConflictSummary => Conflicts.Count == 0
        ? "Harmony / MonoMod 충돌 없음"
        : string.Join(", ", Conflicts.Select(c => $"{c.AssemblyName} (게임 {c.GameAssemblyVersion} vs ML {c.MelonAssemblyVersion})"));
}

public sealed record PatchResult(
    bool Success,
    string Message,
    string? BackupPath,
    string? UpdatedValue);

public sealed record PatchBackupInfo(
    string FilePath,
    string FileName,
    DateTime LastWriteTime);
