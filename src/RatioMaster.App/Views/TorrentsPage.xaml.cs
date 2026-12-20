using Microsoft.UI.Xaml.Input;
using RatioMaster.Services;
using RatioMaster.ViewModels;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;

namespace RatioMaster.Views;

public sealed partial class TorrentsPage : Page
{
    public TorrentsPage()
    {
        ViewModel = App.GetService<TorrentsViewModel>();
        InitializeComponent();
    }

    public TorrentsViewModel ViewModel { get; }

    public static Visibility EmptyVisibility(bool hasTorrents) => hasTorrents ? Visibility.Collapsed : Visibility.Visible;

    public static Visibility NoMatchVisibility(bool hasTorrents, bool hasVisible) => hasTorrents && !hasVisible ? Visibility.Visible : Visibility.Collapsed;

    private void OnSearchAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        SearchBox.Focus(FocusState.Keyboard);
        args.Handled = true;
    }

    private void OnListRightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        if ((e.OriginalSource as FrameworkElement)?.DataContext is TorrentItemViewModel item)
        {
            ViewModel.Selected = item;
        }
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        if (!e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            e.AcceptedOperation = DataPackageOperation.None;
            return;
        }

        e.AcceptedOperation = DataPackageOperation.Copy;
        e.DragUIOverride.Caption = "Add torrents";
        e.DragUIOverride.IsCaptionVisible = true;
    }

    private async void OnDrop(object sender, DragEventArgs e)
    {
        if (!e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            return;
        }

        var deferral = e.GetDeferral();
        try
        {
            var items = await e.DataView.GetStorageItemsAsync();
            var files = items.OfType<StorageFile>().Where(f => !string.IsNullOrEmpty(f.Path)).ToList();
            var torrents = files.Where(f => f.FileType.Equals(".torrent", StringComparison.OrdinalIgnoreCase)).ToList();
            foreach (var file in torrents)
            {
                await ViewModel.AddAsync(file.Path);
            }

            if (torrents.Count == 0)
            {
                await App.GetService<IDialogService>().ShowErrorAsync("No torrent file", "Only .torrent files can be added. Folders and other files are ignored.");
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            await App.GetService<IDialogService>().ShowErrorAsync("Cannot add the dropped files", ex.Message);
        }
        finally
        {
            deferral.Complete();
        }
    }
}
