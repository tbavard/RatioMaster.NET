using RatioMaster.Core.Clients;

namespace RatioMaster.Views;

/// <summary>Picks the emulated client in two steps: the client, then its version. A new client starts at its latest version.</summary>
public sealed partial class ClientPicker : UserControl
{
    public static readonly DependencyProperty ClientNameProperty = DependencyProperty.Register(
        nameof(ClientName), typeof(string), typeof(ClientPicker), new PropertyMetadata(string.Empty, (picker, _) => ((ClientPicker)picker).ShowClient()));

    public static readonly DependencyProperty HeaderProperty = DependencyProperty.Register(
        nameof(Header), typeof(string), typeof(ClientPicker), new PropertyMetadata(null, (picker, _) => ((ClientPicker)picker).ShowHeaders()));

    private readonly ClientCatalog _catalog = App.GetService<ClientCatalog>();
    private bool _updating;

    public ClientPicker()
    {
        InitializeComponent();
        FamilyBox.ItemsSource = _catalog.Families.Select(family => family.Name).ToList();
        ShowClient();
    }

    public string ClientName
    {
        get => (string)GetValue(ClientNameProperty);
        set => SetValue(ClientNameProperty, value);
    }

    /// <summary>Shown above the two lists; leave it empty when the page already labels the control.</summary>
    public string? Header
    {
        get => (string?)GetValue(HeaderProperty);
        set => SetValue(HeaderProperty, value);
    }

    private ClientFamily? SelectedFamily =>
        _catalog.Families.FirstOrDefault(family => family.Name == FamilyBox.SelectedItem as string);

    private void ShowHeaders()
    {
        FamilyBox.Header = string.IsNullOrEmpty(Header) ? null : Header;
        VersionBox.Header = string.IsNullOrEmpty(Header) ? null : "Version";
    }

    /// <summary>An unknown or empty name shows the client the session will really use, without changing the saved value.</summary>
    private void ShowClient()
    {
        var profile = _catalog.GetOrDefault(ClientName ?? string.Empty);
        var family = _catalog.Families.FirstOrDefault(candidate => candidate.Versions.Contains(profile));
        if (family is null)
        {
            return;
        }

        _updating = true;
        try
        {
            FamilyBox.SelectedItem = family.Name;
            VersionBox.ItemsSource = family.Versions.Select(version => version.DisplayVersion).ToList();
            VersionBox.SelectedIndex = family.Versions.ToList().IndexOf(profile);
        }
        finally
        {
            _updating = false;
        }
    }

    private void OnFamilyChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_updating || SelectedFamily is not { Versions.Count: > 0 } family)
        {
            return;
        }

        ClientName = family.Versions[0].Name;
    }

    private void OnVersionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_updating || SelectedFamily is not { } family || VersionBox.SelectedIndex < 0 || VersionBox.SelectedIndex >= family.Versions.Count)
        {
            return;
        }

        ClientName = family.Versions[VersionBox.SelectedIndex].Name;
    }
}
