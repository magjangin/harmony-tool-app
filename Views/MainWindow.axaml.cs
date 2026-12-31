using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using HarmonyToolApp.ViewModels;

namespace HarmonyToolApp.Views;

public partial class MainWindow : Window
{
    private bool _isClosed;
    private bool _isPickerOpen;

    public MainWindow()
    {
        InitializeComponent();
    }

    private MainWindowViewModel? Vm => DataContext as MainWindowViewModel;

    protected override void OnClosed(EventArgs e)
    {
        _isClosed = true;
        Vm?.MarkClosed();
        base.OnClosed(e);
    }

    private async void OnBrowseLibraryDirClick(object? sender, RoutedEventArgs e)
    {
        if (_isClosed || _isPickerOpen) return;
        _isPickerOpen = true;
        try
        {
            var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = "Steam steamapps\\common 폴더 선택",
                AllowMultiple = false
            });
            if (_isClosed) return;

            if (folders.Count > 0 && Vm != null)
            {
                string? path = folders[0].TryGetLocalPath();
                if (!string.IsNullOrEmpty(path))
                    Vm.LibraryCommonPath = path;
            }
        }
        catch (Exception ex)
        {
            if (!_isClosed && Vm != null) Vm.StatusMessage = $"폴더 선택 오류: {ex.Message}";
        }
        finally
        {
            _isPickerOpen = false;
        }
    }

    private async void OnBrowseGameDirClick(object? sender, RoutedEventArgs e)
    {
        if (_isClosed || _isPickerOpen) return;
        _isPickerOpen = true;
        try
        {
            var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = "Unity Mono 게임 설치 폴더 선택",
                AllowMultiple = false
            });
            if (_isClosed) return;

            if (folders.Count > 0 && Vm != null)
            {
                string? path = folders[0].TryGetLocalPath();
                if (!string.IsNullOrEmpty(path))
                {
                    Vm.GameDirPath = path;
                    await Vm.ScanSingleGameCommand.ExecuteAsync(null);
                }
            }
        }
        catch (Exception ex)
        {
            if (!_isClosed && Vm != null) Vm.StatusMessage = $"폴더 선택 오류: {ex.Message}";
        }
        finally
        {
            _isPickerOpen = false;
        }
    }
}
