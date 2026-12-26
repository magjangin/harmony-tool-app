using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using HarmonyToolApp.ViewModels;

namespace HarmonyToolApp.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }

    private MainWindowViewModel? Vm => DataContext as MainWindowViewModel;

    protected override void OnClosed(EventArgs e)
    {
        Vm?.CancelLibraryScanCommand.Execute(null);
        base.OnClosed(e);
    }

    private async void OnBrowseLibraryDirClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = "Steam steamapps\\common 폴더 선택",
                AllowMultiple = false
            });

            if (folders.Count > 0 && Vm != null)
            {
                string? path = folders[0].TryGetLocalPath();
                if (!string.IsNullOrEmpty(path))
                    Vm.LibraryCommonPath = path;
            }
        }
        catch (Exception ex)
        {
            if (Vm != null) Vm.StatusMessage = $"폴더 선택 오류: {ex.Message}";
        }
    }

    private async void OnBrowseGameDirClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = "Unity Mono 게임 설치 폴더 선택",
                AllowMultiple = false
            });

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
            if (Vm != null) Vm.StatusMessage = $"폴더 선택 오류: {ex.Message}";
        }
    }
}
