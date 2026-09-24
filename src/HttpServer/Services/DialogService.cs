using Avalonia.Controls;
using HttpServer.Localization;
using HttpServer.ViewModels;
using HttpServer.Views;

namespace HttpServer.Services;

/// <summary>对话框服务:持有主窗口作为 Owner,统一弹出各对话框。</summary>
public sealed class DialogService
{
    public Window? Owner { get; private set; }

    public Localizer? Loc { get; set; }

    public void AttachOwner(Window owner) => Owner = owner;

    public async Task<bool> ShowVirtualDirectoryDialogAsync(VirtualDirectoryDialogViewModel vm)
    {
        if (Owner is null) return false;
        var dialog = new VirtualDirectoryDialog { DataContext = vm };
        return await dialog.ShowDialog<bool>(Owner);
    }

    public async Task<bool> ShowSettingsDialogAsync(SettingsDialogViewModel vm)
    {
        if (Owner is null) return false;
        var dialog = new SettingsDialog { DataContext = vm };
        return await dialog.ShowDialog<bool>(Owner);
    }

    public async Task ShowMessageAsync(string title, string message)
    {
        if (Owner is null) return;
        var dialog = new MessageDialog
        {
            DataContext = new MessageDialogViewModel(title, message, okText: Loc?["Save"] ?? "OK"),
        };
        await dialog.ShowDialog(Owner);
    }

    public async Task<bool> ConfirmAsync(string title, string message)
    {
        if (Owner is null) return false;
        var dialog = new MessageDialog
        {
            DataContext = new MessageDialogViewModel(
                title, message, isConfirm: true,
                okText: Loc?["Save"] ?? "OK", cancelText: Loc?["Cancel"] ?? "Cancel"),
        };
        return await dialog.ShowDialog<bool>(Owner);
    }
}
