using Microsoft.Win32;

namespace SteamSideload.App.Infrastructure;

public interface IFilePickerService
{
    /// <summary>选择一个 .exe；取消返回 null。</summary>
    string? PickExecutable(string title);

    /// <summary>选择文件夹；取消返回 null。</summary>
    string? PickFolder(string title);
}

public sealed class FilePickerService : IFilePickerService
{
    public string? PickExecutable(string title)
    {
        var dialog = new OpenFileDialog
        {
            Title = title,
            Filter = "可执行文件 (*.exe)|*.exe|所有文件 (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = false
        };

        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public string? PickFolder(string title)
    {
        var dialog = new OpenFolderDialog { Title = title, Multiselect = false };
        return dialog.ShowDialog() == true ? dialog.FolderName : null;
    }
}
