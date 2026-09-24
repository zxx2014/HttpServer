using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using HttpServer.ViewModels;

namespace HttpServer.Views;

public partial class VirtualDirectoryDialog : Window
{
    public VirtualDirectoryDialog()
    {
        InitializeComponent();
    }

    private async void OnBrowse(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not VirtualDirectoryDialogViewModel vm) return;

        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = vm.Loc["PickFolder"],
            AllowMultiple = false,
        });
        if (folders.Count > 0)
        {
            vm.PhysicalPath = folders[0].Path.LocalPath;
        }
    }

    private void OnSave(object? sender, RoutedEventArgs e) => Close(true);

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(false);
}
