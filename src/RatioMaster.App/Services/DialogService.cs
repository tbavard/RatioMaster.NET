using Windows.Storage.Pickers;
using WinRT.Interop;

namespace RatioMaster.Services;

public interface IDialogService
{
    Task<IReadOnlyList<string>> PickTorrentFilesAsync();

    /// <summary>Asks where to save a text file; null when the user cancels.</summary>
    Task<string?> PickTextFileToSaveAsync(string suggestedName);

    Task ShowErrorAsync(string title, string message);

    Task<bool> ConfirmAsync(string title, string message, string confirmText);
}

public sealed class DialogService : IDialogService
{
    // WinUI shows one ContentDialog at a time and throws for a second one: the next waits for the current to close.
    private readonly SemaphoreSlim _oneAtATime = new(1, 1);

    public async Task<IReadOnlyList<string>> PickTorrentFilesAsync()
    {
        var picker = new FileOpenPicker();
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(App.MainWindow));
        picker.FileTypeFilter.Add(".torrent");

        var files = await picker.PickMultipleFilesAsync();
        List<string> paths = [.. files.Select(file => file.Path)];
        return paths;
    }

    public async Task<string?> PickTextFileToSaveAsync(string suggestedName)
    {
        var picker = new FileSavePicker { SuggestedFileName = suggestedName };
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(App.MainWindow));
        picker.FileTypeChoices.Add("Text file", [".txt"]);

        var file = await picker.PickSaveFileAsync();
        return file?.Path;
    }

    public async Task<bool> ConfirmAsync(string title, string message, string confirmText)
    {
        var dialog = new ContentDialog
        {
            Title = title,
            Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
            PrimaryButtonText = confirmText,
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
        };

        return await ShowAsync(dialog) == ContentDialogResult.Primary;
    }

    public async Task ShowErrorAsync(string title, string message)
    {
        var dialog = new ContentDialog
        {
            Title = title,
            Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
            CloseButtonText = "Close",
            DefaultButton = ContentDialogButton.Close,
        };

        await ShowAsync(dialog);
    }

    private async Task<ContentDialogResult> ShowAsync(ContentDialog dialog)
    {
        await _oneAtATime.WaitAsync();
        try
        {
            var root = (FrameworkElement)App.MainWindow.Content;
            dialog.XamlRoot = root.XamlRoot;

            // A dialog lives outside the window content, so it does not inherit a theme forced in the settings.
            dialog.RequestedTheme = root.ActualTheme;
            return await dialog.ShowAsync();
        }
        finally
        {
            _oneAtATime.Release();
        }
    }
}
