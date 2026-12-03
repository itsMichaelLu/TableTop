using System;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;

namespace TableTop.Networking.Discovery;

public sealed class LanLobbyAdvertiser : IDisposable
{
    private const int MaximumPacketsPerUpdate = 64;

    private readonly Func<LobbyAdvertisement?>
        _advertisementProvider;

    private UdpClient? _udp;

    private bool _isDisposed;

    public bool IsRunning => _udp is not null;

    public int LocalPort
        => (_udp?.Client.LocalEndPoint
            as IPEndPoint)?.Port ?? 0;

    public event Action<string>? DiscoveryError;

    public LanLobbyAdvertiser(Func<LobbyAdvertisement?> advertisementProvider)
    {
        _advertisementProvider =
            advertisementProvider
                ?? throw new ArgumentNullException(nameof(advertisementProvider));
    }

    public void Start(int port = LanDiscoveryDefaults.DiscoveryPort)
    {
        ThrowIfDisposed();

        if (port < 0 || port > 65535)
        {
            throw new ArgumentOutOfRangeException(nameof(port));
        }

        if (IsRunning)
        {
            throw new InvalidOperationException("The advertiser is already running.");
        }

        var udp = new UdpClient(AddressFamily.InterNetwork);

        try
        {
            udp.Client.Bind(new IPEndPoint(IPAddress.Any, port));

            udp.Client.Blocking = false;

            _udp = udp;
        }
        catch
        {
            udp.Dispose();

            throw;
        }
    }

    public void Update()
    {
        ThrowIfDisposed();

        if (_udp is null)
            return;

        for (var i = 0;
            i < MaximumPacketsPerUpdate;
            i++)
        {
            var endpoint =
                new IPEndPoint(IPAddress.Any, 0);

            byte[] bytes;

            try
            {
                bytes = _udp.Receive(ref endpoint);
            }
            catch (SocketException exception)
                when (exception.SocketErrorCode
                    == SocketError.WouldBlock)
            {
                break;
            }
            catch (SocketException exception)
            {
                DiscoveryError?.Invoke(exception.Message);

                break;
            }

            ProcessRequest(bytes, endpoint);
        }
    }

    private void ProcessRequest(byte[] bytes, IPEndPoint endpoint)
    {
        if (bytes.Length == 0
            || bytes.Length
                > LanDiscoveryDefaults.MaximumDatagramSizeBytes)
        {
            return;
        }

        LobbyDiscoveryRequest? request;

        try
        {
            request =
                JsonSerializer.Deserialize
                    <LobbyDiscoveryRequest>(bytes);
        }
        catch (JsonException)
        {
            return;
        }

        if (request is null
            || request.ProtocolIdentifier
                != LanDiscoveryDefaults.ProtocolIdentifier
            || request.ProtocolVersion
                != LanDiscoveryDefaults.ProtocolVersion
            || request.RequestId == Guid.Empty)
        {
            return;
        }

        var advertisement = _advertisementProvider();

        // Returning null makes the lobby invisible
        // to discovery requests.

        if (advertisement is null
            || !advertisement.IsValid())
        {
            return;
        }

        var response =
            new LobbyDiscoveryResponse(
                LanDiscoveryDefaults.ProtocolIdentifier,
                LanDiscoveryDefaults.ProtocolVersion,
                request.RequestId,
                advertisement);

        var responseBytes =
            JsonSerializer.SerializeToUtf8Bytes(response);

        if (responseBytes.Length
            > LanDiscoveryDefaults.MaximumDatagramSizeBytes)
        {
            DiscoveryError?.Invoke("The lobby advertisement is too large.");

            return;
        }

        try
        {
            _udp?.Send(responseBytes, responseBytes.Length, endpoint);
        }
        catch (SocketException exception)
        {
            DiscoveryError?.Invoke(exception.Message);
        }
    }

    public void Stop()
    {
        ThrowIfDisposed();

        StopInternal();
    }

    private void StopInternal()
    {
        _udp?.Dispose();

        _udp = null;
    }

    private void ThrowIfDisposed()
    {
        if (_isDisposed)
        {
            throw new ObjectDisposedException(nameof(LanLobbyAdvertiser));
        }
    }

    public void Dispose()
    {
        if (_isDisposed)
            return;

        StopInternal();

        _isDisposed = true;
    }
}
