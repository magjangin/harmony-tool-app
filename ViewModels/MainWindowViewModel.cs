using System.Collections.ObjectModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HarmonyToolApp.Models;
using HarmonyToolApp.Services;

namespace HarmonyToolApp.ViewModels;

public partial class MainWindowViewModel : ObservableObject
{
    private readonly HarmonyConflictScanner _scanner = new();
    private readonly LoaderCfgPatcher _patcher = new();

    private readonly List<GameHarmonyReport> _allLibraryReports = [];
    private CancellationTokenSource? _libraryScanCts;
    private CancellationTokenSource? _batchPatchCts;
    private bool _isClosed;

    public void MarkClosed()
    {
        _isClosed = true;
        CancelSafe(Volatile.Read(ref _libraryScanCts));
        CancelSafe(Volatile.Read(ref _batchPatchCts));
    }

    private static void CancelSafe(CancellationTokenSource? cts)
    {
        if (cts is null) return;
        try { cts.Cancel(); }
        catch (ObjectDisposedException) { }
    }

    [ObservableProperty] private int _selectedTabIndex;
    [ObservableProperty] private string _statusMessage = "Steam 라이브러리를 스캔하거나 단일 게임 폴더를 선택하세요.";

    // Tab 0: Steam Library scan & batch patch
    [ObservableProperty] private string _libraryCommonPath = "";
    [ObservableProperty] private bool _onlyShowConflicts = true;
    [ObservableProperty] private bool _isScanningLibrary;
    [ObservableProperty] private int _scanDone;
    [ObservableProperty] private int _scanTotal = 1;
    [ObservableProperty] private string _libraryScanSummary = "아직 스캔하지 않았습니다.";
    [ObservableProperty] private GameHarmonyReport? _selectedLibraryGame;

    [ObservableProperty] private ObservableCollection<GameHarmonyReport> _filteredLibraryGames = [];
    public bool CanBatchPatch => !IsScanningLibrary && FilteredLibraryGames.Any(r => r.HasMelonLoader && r.MelonRuntimeDir != null && !r.IsAlreadyPatched && r.NeedsPatch);

    partial void OnIsScanningLibraryChanged(bool value) => OnPropertyChanged(nameof(CanBatchPatch));

    // Tab 1: Single game
    [ObservableProperty] private string _gameDirPath = @"H:\steam\steamapps\common\Haste";
    [ObservableProperty] private GameHarmonyReport? _currentReport;
    [ObservableProperty] private bool _isBusy;

    [ObservableProperty] private ObservableCollection<HarmonyConflict> _currentConflicts = [];
    [ObservableProperty] private ObservableCollection<PatchBackupInfo> _currentBackups = [];

    partial void OnIsBusyChanged(bool value)
    {
        OnPropertyChanged(nameof(CanApplyPatch));
        OnPropertyChanged(nameof(CanRollback));
    }

    public bool HasCurrentReport => CurrentReport != null;
    public bool CanApplyPatch => !IsBusy && CurrentReport is { IsMonoGame: true, MelonRuntimeDir: not null };
    public bool CanRollback => !IsBusy && CurrentReport is { HasMelonLoader: true } && (CurrentReport.IsAlreadyPatched || CurrentBackups.Count > 0);
    public string CurrentOverrideDisplay => string.IsNullOrWhiteSpace(CurrentReport?.CurrentMonoSearchPathOverride)
        ? "(비어 있음)"
        : CurrentReport!.CurrentMonoSearchPathOverride!;
    public string RuntimeDisplay => CurrentReport?.MelonRuntimeName != null
        ? $"{CurrentReport.MelonRuntimeName} ({CurrentReport.MelonRuntimeDir})"
        : (CurrentReport?.HasMelonLoader == true ? "런타임 폴더 미발견" : "MelonLoader 미설치");

    public MainWindowViewModel()
    {
        var discovered = HarmonyConflictScanner.DiscoverSteamCommonDirs();
        if (discovered.Count > 0)
            LibraryCommonPath = discovered[0];
    }

    private PatchBackupInfo[]? _pendingBackups;

    partial void OnCurrentReportChanged(GameHarmonyReport? value)
    {
        if (value != null)
        {
            CurrentConflicts = new ObservableCollection<HarmonyConflict>(value.Conflicts);
            var backups = _pendingBackups;
            _pendingBackups = null;
            CurrentBackups = backups is not null
                ? new ObservableCollection<PatchBackupInfo>(backups)
                : new ObservableCollection<PatchBackupInfo>(_patcher.GetBackups(value.GameDir));
        }
        else
        {
            _pendingBackups = null;
            CurrentConflicts = [];
            CurrentBackups = [];
        }

        OnPropertyChanged(nameof(HasCurrentReport));
        OnPropertyChanged(nameof(CanApplyPatch));
        OnPropertyChanged(nameof(CanRollback));
        OnPropertyChanged(nameof(CurrentOverrideDisplay));
        OnPropertyChanged(nameof(RuntimeDisplay));
    }

    partial void OnOnlyShowConflictsChanged(bool value) => RefreshLibraryFilter();

    [RelayCommand]
    private async Task ScanLibraryAsync()
    {
        if (string.IsNullOrWhiteSpace(LibraryCommonPath) || !Directory.Exists(LibraryCommonPath))
        {
            StatusMessage = "유효한 Steam common 폴더 경로를 입력하세요.";
            return;
        }

        _libraryScanCts?.Cancel();
        var cts = new CancellationTokenSource();
        _libraryScanCts = cts;

        IsScanningLibrary = true;
        _allLibraryReports.Clear();
        FilteredLibraryGames = [];
        OnPropertyChanged(nameof(CanBatchPatch));
        ScanDone = 0;
        ScanTotal = 1;
        StatusMessage = "Steam 라이브러리 스캔 중...";

        try
        {
            var progress = new LatestProgress<(int Done, int Total, string CurrentGame)>(p =>
            {
                if (cts.IsCancellationRequested || !ReferenceEquals(_libraryScanCts, cts))
                    return;
                ScanDone = p.Done;
                ScanTotal = Math.Max(1, p.Total);
                StatusMessage = $"스캔 중 ({p.Done}/{p.Total}): {p.CurrentGame}";
            });

            var results = await _scanner.ScanLibraryAsync(LibraryCommonPath, progress, cts.Token);
            if (_isClosed || cts.IsCancellationRequested || !ReferenceEquals(_libraryScanCts, cts))
                return;

            _allLibraryReports.AddRange(results);
            RefreshLibraryFilter();

            int conflictCount = results.Count(r => r.NeedsPatch);
            int unpatchedCount = results.Count(r => r.HasMelonLoader && r.NeedsPatch && !r.IsAlreadyPatched);
            LibraryScanSummary = $"Mono {results.Count}개 중 Harmony/MonoMod 충돌 {conflictCount}개 (미패치 {unpatchedCount}개)";
            StatusMessage = $"스캔 완료 — {LibraryScanSummary}";
        }
        catch (OperationCanceledException)
        {
            if (!_isClosed && ReferenceEquals(_libraryScanCts, cts))
                StatusMessage = "스캔이 취소되었습니다.";
        }
        catch (Exception ex)
        {
            if (!_isClosed && ReferenceEquals(_libraryScanCts, cts))
                StatusMessage = $"스캔 오류: {ex.Message}";
        }
        finally
        {
            if (ReferenceEquals(_libraryScanCts, cts))
            {
                _libraryScanCts = null;
                if (!_isClosed) IsScanningLibrary = false;
            }
            cts.Dispose();
        }
    }

    [RelayCommand]
    private void CancelLibraryScan() => CancelSafe(Volatile.Read(ref _libraryScanCts));

    [RelayCommand]
    private async Task BatchApplyPatchAsync()
    {
        if (IsScanningLibrary) return;
        var targets = FilteredLibraryGames
            .Where(r => r.HasMelonLoader && r.MelonRuntimeDir != null && !r.IsAlreadyPatched && r.NeedsPatch)
            .ToList();

        if (targets.Count == 0)
        {
            StatusMessage = "일괄 패치할 미패치 충돌 게임이 없습니다.";
            return;
        }

        IsScanningLibrary = true;
        ScanDone = 0;
        ScanTotal = targets.Count;
        int ok = 0;
        int fail = 0;
        bool running = true;
        using var cts = new CancellationTokenSource();
        _batchPatchCts = cts;
        var ct = cts.Token;
        var progress = new LatestProgress<(int Index, string Game)>(p =>
        {
            if (!running || _isClosed || ct.IsCancellationRequested) return;
            ScanDone = p.Index;
            StatusMessage = $"일괄 패치 중 ({p.Index}/{targets.Count}): {p.Game}";
        });
        try
        {
            var updates = await Task.Run(() =>
            {
                var refreshedList = new List<(string GameDir, GameHarmonyReport Report)>();
                for (int i = 0; i < targets.Count; i++)
                {
                    if (ct.IsCancellationRequested) break;
                    var target = targets[i];
                    progress.Report((i + 1, target.GameName));
                    try
                    {
                        var res = _patcher.ApplyPatch(target.GameDir, target.MelonRuntimeDir!);
                        if (res.Success) ok++;
                        else fail++;
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        fail++; // 실행 중인 게임이 설정 파일을 잡고 있어도 나머지는 계속한다
                        continue;
                    }

                    try
                    {
                        refreshedList.Add((target.GameDir, _scanner.ScanGame(target.GameDir)));
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        // 패치 성공 후 재스캔 실패는 실패 건수로 이중 집계하지 않는다
                    }
                }
                return refreshedList;
            });

            if (_isClosed) return;

            foreach (var (gameDir, refreshed) in updates)
            {
                int idx = _allLibraryReports.FindIndex(r => string.Equals(r.GameDir, gameDir, StringComparison.OrdinalIgnoreCase));
                if (idx >= 0) _allLibraryReports[idx] = refreshed;
            }

            running = false;
            RefreshLibraryFilter();
            StatusMessage = ct.IsCancellationRequested
                ? $"일괄 패치 중단 — 성공 {ok}개, 실패 {fail}개"
                : $"일괄 패치 완료 — 성공 {ok}개, 실패 {fail}개";
        }
        finally
        {
            running = false;
            if (ReferenceEquals(_batchPatchCts, cts)) _batchPatchCts = null;
            if (!_isClosed) IsScanningLibrary = false;
        }
    }

    [RelayCommand]
    private async Task InspectSelectedLibraryGameAsync()
    {
        if (SelectedLibraryGame == null) return;
        GameDirPath = SelectedLibraryGame.GameDir;
        SelectedTabIndex = 1;
        await ScanSingleGameAsync();
    }

    [RelayCommand]
    private async Task ScanSingleGameAsync()
    {
        if (IsBusy || _isClosed) return;
        if (string.IsNullOrWhiteSpace(GameDirPath) || !Directory.Exists(GameDirPath))
        {
            StatusMessage = "유효한 게임 폴더 경로를 입력하세요.";
            return;
        }

        IsBusy = true;
        StatusMessage = $"검사 중: {GameDirPath}";
        try
        {
            var gameDir = GameDirPath;
            var (report, backups) = await Task.Run(() =>
            {
                var scanned = _scanner.ScanGame(gameDir);
                var foundBackups = _patcher.GetBackups(scanned.GameDir).ToArray();
                return (scanned, foundBackups);
            });
            if (_isClosed) return;
            _pendingBackups = backups;
            CurrentReport = report;
            StatusMessage = $"검사 완료 — {report.GameName}: {report.StatusText}";
        }
        catch (Exception ex)
        {
            if (!_isClosed) StatusMessage = $"검사 실패: {ex.Message}";
        }
        finally
        {
            if (!_isClosed) IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task ApplyPatchAsync()
    {
        if (CurrentReport == null || string.IsNullOrWhiteSpace(CurrentReport.MelonRuntimeDir))
        {
            StatusMessage = "패치할 MelonLoader 런타임 폴더(net35/net472)가 없습니다.";
            return;
        }

        var report = CurrentReport;
        await RunPatchAsync(() => _patcher.ApplyPatch(report.GameDir, report.MelonRuntimeDir!));
    }

    [RelayCommand]
    private async Task RollbackPatchAsync()
    {
        if (CurrentReport == null) return;

        var report = CurrentReport;
        await RunPatchAsync(() => _patcher.RemovePatch(report.GameDir, report.MelonRuntimeDir));
    }

    /// <summary>패치 후 다시 검사한다. 검사 문구가 패치 결과를 덮어쓰지 않게 결과를 마지막에 보여 준다.</summary>
    private async Task RunPatchAsync(Func<PatchResult> patch)
    {
        if (IsBusy) return;
        IsBusy = true;
        string message;
        try
        {
            message = (await Task.Run(patch)).Message;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            message = $"Loader.cfg를 고치지 못했습니다(게임을 끄고 다시 시도): {ex.Message}";
        }
        finally
        {
            if (!_isClosed) IsBusy = false;
        }

        if (_isClosed) return;
        await ScanSingleGameAsync();
        if (!_isClosed) StatusMessage = message;
    }

    [RelayCommand]
    private void OpenLoaderCfg()
    {
        if (CurrentReport == null) return;
        string path = Path.Combine(CurrentReport.GameDir, "UserData", "Loader.cfg");
        if (!File.Exists(path))
        {
            StatusMessage = $"파일을 찾을 수 없습니다: {path}";
            return;
        }

        // .cfg는 연결된 프로그램이 없는 PC가 많아 셸로 열면 예외가 난다.
        try
        {
            var notepad = new ProcessStartInfo("notepad.exe") { UseShellExecute = false };
            notepad.ArgumentList.Add(path);
            using var _ = Process.Start(notepad);
        }
        catch (Exception ex)
        {
            StatusMessage = $"Loader.cfg 열기 실패: {ex.Message}";
        }
    }

    private void RefreshLibraryFilter()
    {
        IEnumerable<GameHarmonyReport> source = OnlyShowConflicts
            ? _allLibraryReports.Where(r => r.NeedsPatch)
            : _allLibraryReports;

        FilteredLibraryGames = new ObservableCollection<GameHarmonyReport>(source);
        OnPropertyChanged(nameof(CanBatchPatch));
    }
}
