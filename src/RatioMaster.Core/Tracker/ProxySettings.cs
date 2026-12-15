using System.Net;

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

    public IWebProxy? ToWebProxy()
    {
        if (!IsEnabled)
        {
            return null;
        }

        var scheme = Type switch
        {
            ProxyType.Http => "http",
            ProxyType.Socks4 => "socks4",
            ProxyType.Socks4a => "socks4a",
            ProxyType.Socks5 => "socks5",
            _ => throw new InvalidOperationException(),
        };

        var proxy = new WebProxy(new Uri($"{scheme}://{Host}:{Port}"));
        if (!string.IsNullOrEmpty(UserName))
        {
            proxy.Credentials = new NetworkCredential(UserName, Password ?? string.Empty);
        }

        return proxy;
    }
}
