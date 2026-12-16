using System.Collections.ObjectModel;
using RatioMaster.ViewModels;

namespace RatioMaster.Services;

public static class TorrentSort
{
    public static void Apply(ObservableCollection<TorrentItemViewModel> items, string? key)
    {
        var ordered = Order(items, key).ToList();
        for (var index = 0; index < ordered.Count; index++)
        {
            var current = items.IndexOf(ordered[index]);
            if (current != index)
            {
                items.Move(current, index);
            }
        }
    }

    private static IEnumerable<TorrentItemViewModel> Order(IEnumerable<TorrentItemViewModel> items, string? key) => key switch
    {
        "ratio" => items.OrderByDescending(item => item.Snapshot?.Ratio ?? -1).ThenBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase),
        "status" => items.OrderByDescending(item => item.IsRunning).ThenBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase),
        _ => items.OrderBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase),
    };
}
