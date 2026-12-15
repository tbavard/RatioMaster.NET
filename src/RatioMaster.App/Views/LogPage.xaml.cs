using System.Collections.Specialized;
using RatioMaster.ViewModels;

namespace RatioMaster.Views;

public sealed partial class LogPage : Page
{
    public LogPage()
    {
        ViewModel = App.GetService<LogViewModel>();
        InitializeComponent();
        ViewModel.Entries.CollectionChanged += OnEntriesChanged;
    }

    public LogViewModel ViewModel { get; }

    private void OnEntriesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == NotifyCollectionChangedAction.Add && ViewModel.Entries.Count > 0)
        {
            Entries.ScrollIntoView(ViewModel.Entries[^1]);
        }
    }
}
