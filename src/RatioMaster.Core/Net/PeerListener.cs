using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace RatioMaster.Core.Net;

/// <summary>
/// Accepts incoming connections on the announced port and answers BitTorrent handshakes, so the port looks
/// open to peers and trackers that probe it. One listener serves every torrent announced on its port, each
/// with its own peer id, as a real client does.
/// </summary>
public sealed class PeerListener : IDisposable
{
    private const string Protocol = "BitTorrent protocol";
    private const int HandshakeLength = 68;
    private const int InfoHashEnd = 48;
    private const int MaxPendingConnections = 64;
    private static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan DrainTimeout = TimeSpan.FromSeconds(2);
    private static readonly ConcurrentDictionary<int, PeerListener> Shared = new();
    private static readonly object SharedGate = new();

    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _cts = new();
    private readonly ConcurrentDictionary<string, byte[]> _torrents = new();
    private readonly Task _acceptLoop;
    private readonly SemaphoreSlim _slots = new(MaxPendingConnections);

    private PeerListener(TcpListener listener)
    {
        _listener = listener;
        Port = ((IPEndPoint)listener.LocalEndpoint).Port;
        _acceptLoop = Task.Run(AcceptLoopAsync);
    }

    public int Port { get; }

    /// <summary>Starts a listener of its own for one torrent, or returns null when the port cannot be bound.</summary>
    public static PeerListener? TryStart(int port, byte[] infoHash, byte[] peerId, IPAddress? address = null)
    {
        var listener = TryBind(port, address);
        listener?.Add(infoHash, peerId);
        return listener;
    }

    /// <summary>
    /// Answers for this torrent on the port, sharing the listener with the other torrents announced on it;
    /// port 0 opens a new listener on a port the system picks. Returns null when the port cannot be bound.
    /// Disposing the result stops answering for the torrent.
    /// </summary>
    public static Registration? Register(int port, byte[] infoHash, byte[] peerId, IPAddress? address = null)
    {
        lock (SharedGate)
        {
            if (port == 0 || !Shared.TryGetValue(port, out var listener))
            {
                listener = TryBind(port, address);
                if (listener is null)
                {
                    return null;
                }

                Shared[listener.Port] = listener;
            }

            var key = listener.Add(infoHash, peerId);
            return new Registration(listener.Port, () =>
            {
                lock (SharedGate)
                {
                    listener._torrents.TryRemove(key, out _);
                    if (listener._torrents.IsEmpty && Shared.TryRemove(listener.Port, out _))
                    {
                        listener.Dispose();
                    }
                }
            });
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        _listener.Stop();
        try
        {
            _acceptLoop.Wait(TimeSpan.FromSeconds(2));
        }
        catch (AggregateException)
        {
        }

        _cts.Dispose();
    }

    private static PeerListener? TryBind(int port, IPAddress? address)
    {
        // Exclusive, so no other socket can bind the same port on a more specific address and take its connections.
        var listener = new TcpListener(address ?? IPAddress.Any, port) { ExclusiveAddressUse = true };
        try
        {
            listener.Start();
        }
        catch (SocketException)
        {
            return null;
        }

        return new PeerListener(listener);
    }

    private string Add(byte[] infoHash, byte[] peerId)
    {
        var normalized = new byte[20];
        Array.Copy(peerId, normalized, Math.Min(peerId.Length, normalized.Length));
        var key = Convert.ToHexString(infoHash);
        _torrents[key] = normalized;
        return key;
    }

    private async Task AcceptLoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync(_cts.Token).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
            {
                return;
            }
            catch (SocketException)
            {
                // A single failed accept must not silence the listener for good.
                await Task.Delay(200, CancellationToken.None).ConfigureAwait(false);
                continue;
            }

            if (!_slots.Wait(0))
            {
                client.Dispose();
                continue;
            }

            _ = HandleAsync(client);
        }
    }

    private async Task HandleAsync(TcpClient client)
    {
        using (client)
        {
            try
            {
                await HandleCoreAsync(client).ConfigureAwait(false);
            }
            finally
            {
                _slots.Release();
            }
        }
    }

    /// <summary>The info-hash ends at byte 48: answer then, without waiting for the peer id some peers send late.</summary>
    private async Task HandleCoreAsync(TcpClient client)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
            timeout.CancelAfter(ReadTimeout);

            var stream = client.GetStream();
            var buffer = new byte[InfoHashEnd];
            await stream.ReadExactlyAsync(buffer, timeout.Token).ConfigureAwait(false);
            if (buffer[0] == Protocol.Length
                && buffer.AsSpan(1, Protocol.Length).SequenceEqual(Encoding.ASCII.GetBytes(Protocol))
                && _torrents.TryGetValue(Convert.ToHexString(buffer, 28, 20), out var peerId))
            {
                await stream.WriteAsync(BuildHandshake(buffer.AsSpan(28, 20), peerId), timeout.Token).ConfigureAwait(false);
            }

            await CloseGracefullyAsync(client, stream).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or SocketException or ObjectDisposedException)
        {
        }
    }

    /// <summary>
    /// Closing a socket that still holds unread bytes (the rest of the peer's handshake, its next messages) sends a
    /// reset, which can make the peer drop our answer before reading it. Finish sending, then drain until the peer
    /// closes or a short delay passes.
    /// </summary>
    private async Task CloseGracefullyAsync(TcpClient client, NetworkStream stream)
    {
        client.Client.Shutdown(SocketShutdown.Send);
        using var drain = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
        drain.CancelAfter(DrainTimeout);
        var scratch = new byte[1024];
        while (await stream.ReadAsync(scratch, drain.Token).ConfigureAwait(false) > 0)
        {
        }
    }

    private static byte[] BuildHandshake(ReadOnlySpan<byte> infoHash, byte[] peerId)
    {
        var handshake = new byte[HandshakeLength];
        handshake[0] = (byte)Protocol.Length;
        Encoding.ASCII.GetBytes(Protocol).CopyTo(handshake, 1);
        infoHash.CopyTo(handshake.AsSpan(28));
        peerId.CopyTo(handshake, 48);
        return handshake;
    }

    public sealed class Registration(int port, Action release) : IDisposable
    {
        private Action? _release = release;

        public int Port { get; } = port;

        public void Dispose() => Interlocked.Exchange(ref _release, null)?.Invoke();
    }
}
