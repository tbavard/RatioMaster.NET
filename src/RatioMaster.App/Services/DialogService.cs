using Windows.Storage.Pickers;
using WinRT.Interop;

namespace RatioMaster.Services;

public interface IDialogService
{
    Task<IReadOnlyList<string>> PickTorrentFilesAsync();

    Task ShowErrorAsync(string title, string message);
}

public sealed class DialogService : IDialogService
{
    public async Task<IReadOnlyList<string>> PickTorrentFilesAsync()
    {
        var picker = new FileOpenPicker();
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(App.MainWindow));
        picker.FileTypeFilter.Add(".torrent");

        var files = await picker.PickMultipleFilesAsync();
        return files.Select(file => file.Path).ToList();
    }

    public async Task ShowErrorAsync(string title, string message)
    {
        var dialog = new ContentDialog
        {
            Title = title,
            Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
            CloseButtonText = "Close",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = App.MainWindow.Content.XamlRoot,
        };

        await dialog.ShowAsync();
    }
}
