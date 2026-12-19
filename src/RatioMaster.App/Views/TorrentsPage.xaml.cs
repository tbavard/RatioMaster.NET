using Microsoft.UI.Xaml.Input;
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

    public Visibility EmptyVisibility(bool hasTorrents) => hasTorrents ? Visibility.Collapsed : Visibility.Visible;

    public Visibility NoMatchVisibility(bool hasTorrents, bool hasVisible) => hasTorrents && !hasVisible ? Visibility.Visible : Visibility.Collapsed;

    private void OnListRightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        if ((e.OriginalSource as FrameworkElement)?.DataContext is TorrentItemViewModel item)
        {
            ViewModel.Selected = item;
        }
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.AcceptedOperation = e.DataView.Contains(StandardDataFormats.StorageItems) ? DataPackageOperation.Copy : DataPackageOperation.None;
    }

    private async void OnDrop(object sender, DragEventArgs e)
    {
        if (!e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            return;
        }

        var items = await e.DataView.GetStorageItemsAsync();
        foreach (var file in items.OfType<StorageFile>().Where(f => f.FileType.Equals(".torrent", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(f.Path)))
        {
            await ViewModel.AddAsync(file.Path);
        }
    }
}
