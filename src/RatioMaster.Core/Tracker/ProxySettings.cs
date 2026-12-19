namespace RatioMaster.Core.Tracker;

public enum ProxyType
{
    None,
    Http,
    Socks4,
    Socks4a,
    Socks5,
}

public sealed record ProxySettings(
    ProxyType Type = ProxyType.None,
    string Host = "",
    int Port = 0,
    string? UserName = null,
    string? Password = null)
{
    public static ProxySettings None { get; } = new();

    public bool IsEnabled => Type != ProxyType.None && !string.IsNullOrWhiteSpace(Host) && Port is > 0 and <= 65535;
}
