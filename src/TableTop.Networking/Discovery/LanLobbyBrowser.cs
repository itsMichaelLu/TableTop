using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;

namespace TableTop.Networking.Discovery;

public sealed class LanLobbyBrowser : IDisposable
{
    private const int MaximumPacketsPerUpdate = 64;

    private readonly Dictionary<Guid, DiscoveredLobby>
        _lobbies = new();

    private readonly Dictionary<Guid, long>
        _lastSeen = new();

    private readonly Stopwatch _clock = Stopwatch.StartNew();

    private readonly IPEndPoint _discoveryEndpoint;

    private UdpClient? _udp;

    private Guid _currentRequestId;

    private long _lastDiscoveryTime;

    private bool _isDisposed;

    public TimeSpan DiscoveryInterval { get; }

    public TimeSpan LobbyExpiration { get; }

    public bool IsRunning => _udp is not null;

    public IReadOnlyCollection<DiscoveredLobby> Lobbies => _lobbies.Values.ToArray();

    public event Action<DiscoveredLobby>? LobbyAdded;

    public event Action<DiscoveredLobby>? LobbyUpdated;

    public event Action<Guid>? LobbyRemoved;

    public event Action<string>? DiscoveryError;

    public LanLobbyBrowser(
        int discoveryPort =
            LanDiscoveryDefaults.DiscoveryPort,
        TimeSpan? discoveryInterval = null,
        TimeSpan? lobbyExpiration = null,
        IPAddress? discoveryAddress = null)
    {
        if (discoveryPort < 1
            || discoveryPort > 65535)
        {
            throw new ArgumentOutOfRangeException(nameof(discoveryPort));
        }

        DiscoveryInterval =
            discoveryInterval
                ?? LanDiscoveryDefaults.DiscoveryInterval;

        LobbyExpiration =
            lobbyExpiration
                ?? LanDiscoveryDefaults.LobbyExpiration;

        if (DiscoveryInterval <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(discoveryInterval));
        }

        if (LobbyExpiration <= DiscoveryInterval)
        {
            throw new ArgumentOutOfRangeException(nameof(lobbyExpiration));
        }

        var address = discoveryAddress ?? IPAddress.Broadcast;

        if (address.AddressFamily
            != AddressFamily.InterNetwork)
        {
            throw new ArgumentException("LAN discovery currently requires IPv4.", nameof(discoveryAddress));
        }

        _discoveryEndpoint =
            new IPEndPoint(address, discoveryPort);
    }

    public void Start()
    {
        ThrowIfDisposed();

        if (IsRunning)
        {
            throw new InvalidOperationException("The lobby browser is already running.");
        }

        var udp = new UdpClient(AddressFamily.InterNetwork);

        try
        {
            udp.EnableBroadcast = true;

            udp.Client.Bind(new IPEndPoint(IPAddress.Any, 0));

            udp.Client.Blocking = false;

            _udp = udp;

            Refresh();
        }
        catch
        {
            _udp = null;

            udp.Dispose();

            throw;
        }
    }

    public void Refresh()
    {
        ThrowIfDisposed();

        if (_udp is null)
        {
            throw new InvalidOperationException("The lobby browser is not running.");
        }

        _currentRequestId = Guid.NewGuid();

        _lastDiscoveryTime = _clock.ElapsedMilliseconds;

        var request =
            new LobbyDiscoveryRequest(LanDiscoveryDefaults.ProtocolIdentifier, LanDiscoveryDefaults.ProtocolVersion, _currentRequestId);

        var bytes =
            JsonSerializer.SerializeToUtf8Bytes(request);

        try
        {
            _udp.Send(bytes, bytes.Length, _discoveryEndpoint);
        }
        catch (SocketException exception)
        {
            DiscoveryError?.Invoke(exception.Message);
        }
    }

    public void Update()
    {
        ThrowIfDisposed();

        if (_udp is null)
            return;

        ReceiveResponses();

        RemoveExpiredLobbies();

        var elapsed =
            _clock.ElapsedMilliseconds
                - _lastDiscoveryTime;

        if (elapsed
            >= DiscoveryInterval.TotalMilliseconds)
        {
            Refresh();
        }
    }

    private void ReceiveResponses()
    {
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

            ProcessResponse(bytes, endpoint);
        }
    }

    private void ProcessResponse(byte[] bytes, IPEndPoint endpoint)
    {
        if (bytes.Length == 0
            || bytes.Length
                > LanDiscoveryDefaults.MaximumDatagramSizeBytes)
        {
            return;
        }

        LobbyDiscoveryResponse? response;

        try
        {
            response =
                JsonSerializer.Deserialize
                    <LobbyDiscoveryResponse>(bytes);
        }
        catch (JsonException)
        {
            return;
        }

        if (response is null
            || response.ProtocolIdentifier
                != LanDiscoveryDefaults.ProtocolIdentifier
            || response.ProtocolVersion
                != LanDiscoveryDefaults.ProtocolVersion
            || response.RequestId != _currentRequestId
            || response.Advertisement is null
            || !response.Advertisement.IsValid())
        {
            return;
        }

        var advertisement = response.Advertisement;

        var lobby =
            new DiscoveredLobby(advertisement, endpoint.Address, DateTimeOffset.UtcNow);

        var alreadyExists =
            _lobbies.TryGetValue(lobby.LobbyId, out var previous);

        _lobbies[lobby.LobbyId] = lobby;

        _lastSeen[lobby.LobbyId] = _clock.ElapsedMilliseconds;

        if (!alreadyExists)
        {
            LobbyAdded?.Invoke(lobby);
        }
        else if (previous!.Advertisement
                    != lobby.Advertisement
                || !previous.Address.Equals(
                    lobby.Address))
        {
            LobbyUpdated?.Invoke(lobby);
        }
    }

    private void RemoveExpiredLobbies()
    {
        var now = _clock.ElapsedMilliseconds;

        var expired = _lastSeen
            .Where(entry =>
                now - entry.Value
                    >= LobbyExpiration.TotalMilliseconds)
            .Select(entry => entry.Key)
            .ToArray();

        foreach (var lobbyId in expired)
        {
            _lastSeen.Remove(lobbyId);

            _lobbies.Remove(lobbyId);

            LobbyRemoved?.Invoke(lobbyId);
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

        _currentRequestId = Guid.Empty;

        var lobbyIds = _lobbies.Keys.ToArray();

        _lobbies.Clear();

        _lastSeen.Clear();

        foreach (var lobbyId in lobbyIds)
        {
            LobbyRemoved?.Invoke(lobbyId);
        }
    }

    private void ThrowIfDisposed()
    {
        if (_isDisposed)
        {
            throw new ObjectDisposedException(nameof(LanLobbyBrowser));
        }
    }

    public void Dispose()
    {
        if (_isDisposed)
            return;

        _isDisposed = true;

        StopInternal();
    }
}
