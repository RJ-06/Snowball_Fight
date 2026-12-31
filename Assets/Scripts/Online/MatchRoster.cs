using System.Collections.Generic;
using FishNet.Broadcast;
using FishNet.Connection;
using FishNet.Managing;
using FishNet.Transporting;
using UnityEngine;

/// <summary>
/// What a player tells the server about themselves before they spawn. A loadout can be added here.
/// </summary>
public struct PlayerInfoBroadcast : IBroadcast
{
    public string Name;
}

/// <summary>
/// Sends our player info when we join a match, and on the server keeps everyone's.
/// </summary>
[RequireComponent(typeof(NetworkManager))]
[RequireComponent(typeof(OnlineSession))]
public class MatchRoster : MonoBehaviour
{
    private readonly Dictionary<NetworkConnection, PlayerInfoBroadcast> _players = new();
    private NetworkManager _manager;
    private OnlineSession _online;

    // Start, because a duplicate NetworkManager has removed itself by then.
    private void Start()
    {
        _manager = GetComponent<NetworkManager>();
        _online = GetComponent<OnlineSession>();
        _manager.ClientManager.OnAuthenticated += SendInfo;
        _manager.ServerManager.RegisterBroadcast<PlayerInfoBroadcast>(OnInfoReceived);
        _manager.ServerManager.OnRemoteConnectionState += OnRemoteConnectionState;
        _manager.ServerManager.OnServerConnectionState += OnServerConnectionState;
    }

    /// <summary>
    /// Server only. False until that player's info has arrived.
    /// </summary>
    public bool TryGetInfo(NetworkConnection connection, out PlayerInfoBroadcast info) =>
        _players.TryGetValue(connection, out info);

    private void SendInfo() =>
        _manager.ClientManager.Broadcast(new PlayerInfoBroadcast { Name = _online.PlayerName });

    private void OnInfoReceived(NetworkConnection connection, PlayerInfoBroadcast info, Channel channel)
    {
        info.Name = OnlineSession.CleanName(info.Name);
        if (info.Name.Length == 0)
            info.Name = "Player";
        _players[connection] = info;
    }

    private void OnRemoteConnectionState(NetworkConnection connection, RemoteConnectionStateArgs args)
    {
        if (args.ConnectionState == RemoteConnectionState.Stopped)
            _players.Remove(connection);
    }

    private void OnServerConnectionState(ServerConnectionStateArgs args)
    {
        if (args.ConnectionState == LocalConnectionState.Stopped)
            _players.Clear();
    }
}
