namespace HttpServer.ViewModels;

/// <summary>提示 / 确认对话框的视图模型。</summary>
public sealed class MessageDialogViewModel
{
    public MessageDialogViewModel(
        string title,
        string message,
        bool isConfirm = false,
        string okText = "OK",
        string cancelText = "Cancel")
    {
        Title = title;
        Message = message;
        IsConfirm = isConfirm;
        OkText = okText;
        CancelText = cancelText;
    }

    public string Title { get; }

    public string Message { get; }

    public bool IsConfirm { get; }

    public string OkText { get; }

    public string CancelText { get; }
}
