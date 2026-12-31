using System;
using System.Threading.Tasks;
using FishNet.Managing;
using FishNet.Transporting;
using FishNet.Transporting.UTP;
using Unity.Services.Multiplayer;

/// <summary>
/// Lets a Unity Session start and stop FishNet. The session sets up Relay, then calls this on the
/// host and on every client.
/// </summary>
public class FishNetSessionHandler : INetworkHandler
{
    private const float ConnectTimeoutSeconds = 15f;

    private readonly NetworkManager _manager;
    private readonly UnityTransport _transport;

    public FishNetSessionHandler(NetworkManager manager)
    {
        _manager = manager;
        _transport = manager.TransportManager.GetTransport<UnityTransport>();
    }

    public Task StartAsync(NetworkConfiguration configuration)
    {
        // Clients use this too. RelayClientData is only filled in for Netcode for Entities.
        _transport.SetRelayServerData(configuration.RelayServerData);
        return ConnectAsync(configuration.Role != NetworkRole.Client);
    }

    /// <summary>
    /// Connects without Relay or a session, for testing on one computer.
    /// </summary>
    public Task StartLocalAsync(bool asHost)
    {
        _transport.SetConnectionData("127.0.0.1", 7777);
        return ConnectAsync(asHost);
    }

    /// <summary>
    /// Safe to call when already stopped.
    /// </summary>
    public Task StopAsync()
    {
        if (_transport.GetConnectionState(false) != LocalConnectionState.Stopped)
            _manager.ClientManager.StopConnection();

        // Tells clients straight away, rather than leaving them to time out.
        if (_transport.GetConnectionState(true) != LocalConnectionState.Stopped)
            _manager.ServerManager.StopConnection(true);

        return Task.CompletedTask;
    }

    private async Task ConnectAsync(bool asHost)
    {
        // The server goes first, so the host's own client connects to it in memory.
        if (asHost && !_manager.ServerManager.StartConnection())
        {
            await StopAsync();
            throw new Exception("The FishNet server could not start.");
        }

        var connected = new TaskCompletionSource<bool>();
        void OnState(ClientConnectionStateArgs args)
        {
            if (args.ConnectionState == LocalConnectionState.Started)
                connected.TrySetResult(true);
            else if (args.ConnectionState == LocalConnectionState.Stopped)
                connected.TrySetResult(false);
        }

        _manager.ClientManager.OnClientConnectionState += OnState;
        try
        {
            bool started = _manager.ClientManager.StartConnection();
            if (started)
                await Task.WhenAny(connected.Task, Task.Delay(TimeSpan.FromSeconds(ConnectTimeoutSeconds)));

            if (!started || !connected.Task.IsCompleted || !connected.Task.Result)
            {
                await StopAsync();
                throw new TimeoutException("Could not connect to the host.");
            }
        }
        finally
        {
            _manager.ClientManager.OnClientConnectionState -= OnState;
        }
    }
}
