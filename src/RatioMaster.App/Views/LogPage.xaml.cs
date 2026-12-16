using System.Collections.Specialized;
using Microsoft.UI;
using Microsoft.UI.Xaml.Media;
using RatioMaster.Services;
using RatioMaster.ViewModels;
using Windows.UI;

namespace RatioMaster.Views;

public sealed partial class LogPage : Page
{
    private static readonly Brush[] Palette =
    [
        Brush(0x3B, 0x82, 0xF6),
        Brush(0x14, 0xB8, 0xA6),
        Brush(0xA8, 0x55, 0xF7),
        Brush(0xEC, 0x48, 0x99),
        Brush(0x84, 0xCC, 0x16),
        Brush(0x06, 0xB6, 0xD4),
        Brush(0x63, 0x66, 0xF1),
        Brush(0xF4, 0x72, 0xB6),
    ];

    public LogPage()
    {
        ViewModel = App.GetService<LogViewModel>();
        InitializeComponent();
        ViewModel.Entries.CollectionChanged += OnEntriesChanged;
    }

    public LogViewModel ViewModel { get; }

    public static Brush SourceBrush(int colorIndex) => Palette[Math.Abs(colorIndex) % Palette.Length];

    private static SolidColorBrush Brush(byte red, byte green, byte blue) => new(Color.FromArgb(255, red, green, blue));

    private void OnEntriesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (ViewModel.Follow && e.Action == NotifyCollectionChangedAction.Add && ViewModel.Entries.Count > 0)
        {
            LogList.ScrollIntoView(ViewModel.Entries[^1]);
        }
    }

    private void OnCopyClick(object sender, RoutedEventArgs e) =>
        ViewModel.Copy(LogList.SelectedItems.OfType<LogEntry>().ToList());
}
