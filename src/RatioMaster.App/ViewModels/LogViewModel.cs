using System.Collections.ObjectModel;
using Windows.ApplicationModel.DataTransfer;
using RatioMaster.Services;

namespace RatioMaster.ViewModels;

public sealed partial class LogViewModel(InMemoryLogStore store) : ObservableObject
{
    public ObservableCollection<LogEntry> Entries => store.Entries;

    [RelayCommand]
    private void Clear() => store.Clear();

    [RelayCommand]
    private void CopyAll()
    {
        var package = new DataPackage();
        package.SetText(string.Join(Environment.NewLine, store.Entries));
        Clipboard.SetContent(package);
    }
}
