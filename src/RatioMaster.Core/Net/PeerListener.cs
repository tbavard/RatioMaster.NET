using System.Net;
using System.Net.Sockets;
using System.Text;

namespace RatioMaster.Core.Net;

/// <summary>
/// Accepts incoming connections on the announced port and answers BitTorrent handshakes for one
/// torrent, so the port looks open to peers and trackers that probe it.
/// </summary>
public sealed class PeerListener : IDisposable
{
    private const string Protocol = "BitTorrent protocol";
    private const int HandshakeLength = 68;
    private const int MaxPendingConnections = 64;
    private static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(1);

    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _cts = new();
    private readonly byte[] _infoHash;
    private readonly byte[] _peerId;
    private readonly Task _acceptLoop;
    private readonly SemaphoreSlim _slots = new(MaxPendingConnections);

    private PeerListener(TcpListener listener, byte[] infoHash, byte[] peerId)
    {
        _listener = listener;
        _infoHash = infoHash;
        _peerId = NormalizePeerId(peerId);
        Port = ((IPEndPoint)listener.LocalEndpoint).Port;
        _acceptLoop = Task.Run(AcceptLoopAsync);
    }

    public int Port { get; }

    /// <summary>Starts listening, or returns null when the port cannot be bound (for example it is already in use).</summary>
    public static PeerListener? TryStart(int port, byte[] infoHash, byte[] peerId, IPAddress? address = null)
    {
        var listener = new TcpListener(address ?? IPAddress.Any, port);
        try
        {
            listener.Start();
        }
        catch (SocketException)
        {
            return null;
        }

        return new PeerListener(listener, infoHash, peerId);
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

    private static byte[] NormalizePeerId(byte[] peerId)
    {
        var result = new byte[20];
        Array.Copy(peerId, result, Math.Min(peerId.Length, result.Length));
        return result;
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

    private async Task HandleCoreAsync(TcpClient client)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
            timeout.CancelAfter(ReadTimeout);

            var stream = client.GetStream();
            var buffer = new byte[HandshakeLength];
            await stream.ReadExactlyAsync(buffer, timeout.Token).ConfigureAwait(false);
            if (IsHandshakeForThisTorrent(buffer))
            {
                await stream.WriteAsync(BuildHandshake(), timeout.Token).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or SocketException or ObjectDisposedException)
        {
        }
    }

    private bool IsHandshakeForThisTorrent(ReadOnlySpan<byte> buffer) =>
        buffer[0] == Protocol.Length
        && buffer.Slice(1, Protocol.Length).SequenceEqual(Encoding.ASCII.GetBytes(Protocol))
        && buffer.Slice(28, 20).SequenceEqual(_infoHash);

    private byte[] BuildHandshake()
    {
        var handshake = new byte[HandshakeLength];
        handshake[0] = (byte)Protocol.Length;
        Encoding.ASCII.GetBytes(Protocol).CopyTo(handshake, 1);
        _infoHash.CopyTo(handshake, 28);
        _peerId.CopyTo(handshake, 48);
        return handshake;
    }
}
