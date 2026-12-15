using System.Text.Json;

namespace RatioMaster.Core.Clients;

public sealed class ClientCatalog
{
    public const string DefaultClientName = "uTorrent 3.3.2";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private readonly Dictionary<string, ClientProfile> _byName;

    public ClientCatalog(IEnumerable<ClientProfile> profiles)
    {
        Profiles = profiles.ToList();
        if (Profiles.Count == 0)
        {
            throw new ArgumentException("The catalog needs at least one client.", nameof(profiles));
        }

        _byName = new Dictionary<string, ClientProfile>(StringComparer.OrdinalIgnoreCase);
        foreach (var profile in Profiles)
        {
            _byName[profile.Name] = profile;
        }

        Families = Profiles
            .GroupBy(profile => profile.Family ?? profile.Name, StringComparer.OrdinalIgnoreCase)
            .Select(group => new ClientFamily(group.Key, group.ToList()))
            .ToList();
    }

    public IReadOnlyList<ClientProfile> Profiles { get; }

    public IReadOnlyList<ClientFamily> Families { get; }

    public static ClientCatalog LoadDefault()
    {
        using var stream = OpenEmbedded();
        return Load(stream);
    }

    /// <summary>The text of the embedded catalog, used as a starting point for a user-edited copy.</summary>
    public static string ReadEmbeddedJson()
    {
        using var reader = new StreamReader(OpenEmbedded());
        return reader.ReadToEnd();
    }

    private static Stream OpenEmbedded() =>
        typeof(ClientCatalog).Assembly.GetManifestResourceStream("RatioMaster.Core.clients.json")
        ?? throw new InvalidOperationException("The embedded clients.json resource is missing.");

    public static ClientCatalog Load(Stream json)
    {
        var profiles = JsonSerializer.Deserialize<List<ClientProfile>>(json, JsonOptions);
        return new ClientCatalog(profiles ?? []);
    }

    public static ClientCatalog LoadFile(string path)
    {
        using var stream = File.OpenRead(path);
        return Load(stream);
    }

    public bool TryGet(string name, out ClientProfile profile) => _byName.TryGetValue(name, out profile!);

    public ClientProfile GetOrDefault(string name)
    {
        if (_byName.TryGetValue(name, out var profile))
        {
            return profile;
        }

        return _byName.TryGetValue(DefaultClientName, out var fallback) ? fallback : Profiles[0];
    }

    public ClientFamily? FindFamily(string name) =>
        Families.FirstOrDefault(family => string.Equals(family.Name, name, StringComparison.OrdinalIgnoreCase));
}
