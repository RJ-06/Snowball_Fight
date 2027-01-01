using System.Collections.Generic;
using FishNet;
using FishNet.Connection;
using FishNet.Managing;
using FishNet.Managing.Scened;
using FishNet.Object;
using UnityEngine;

/// <summary>
/// Spawns the players once everyone has loaded the arena, split evenly between the teams.
/// Only does anything on the server.
/// </summary>
public class MatchSpawner : MonoBehaviour
{
    [SerializeField] private NetworkObject _playerPrefab;
    [SerializeField] private Transform[] _team1Spawns;
    [SerializeField] private Transform[] _team2Spawns;
    [Tooltip("Seconds to wait for everyone to load. After that the match begins without them, and they spawn when they arrive.")]
    [SerializeField, Min(0f)] private float _maxWait = 20f;

    private readonly List<NetworkConnection> _waiting = new();
    private readonly Dictionary<NetworkConnection, bool> _teams = new();
    private NetworkManager _manager;
    private MatchRoster _roster;
    private float _giveUpTime;
    private bool _hasBegun;
    private int _nextTeam1Spawn;
    private int _nextTeam2Spawn;

    private void Awake()
    {
        _manager = InstanceFinder.NetworkManager;
        if (_manager == null)
        {
            Debug.LogWarning("There is no NetworkManager. Press Play from StartScene instead.", this);
            enabled = false;
            return;
        }

        _roster = _manager.GetComponent<MatchRoster>();
        _giveUpTime = Time.time + _maxWait;
        _manager.SceneManager.OnClientPresenceChangeEnd += OnClientPresenceChanged;
    }

    private void OnDestroy()
    {
        if (_manager != null && _manager.SceneManager != null)
            _manager.SceneManager.OnClientPresenceChangeEnd -= OnClientPresenceChanged;
    }

    private void OnClientPresenceChanged(ClientPresenceChangeEventArgs args)
    {
        if (args.Scene != gameObject.scene)
            return;

        if (args.Added)
        {
            _waiting.Add(args.Connection);
        }
        else
        {
            _waiting.Remove(args.Connection);
            _teams.Remove(args.Connection);
        }
    }

    private void Update()
    {
        if (!_manager.IsServerStarted || _waiting.Count == 0)
            return;

        if (!_hasBegun)
        {
            // Together, because players start losing health to the cold as soon as they spawn.
            _hasBegun = CountReady() >= OnlineSession.Instance.ExpectedPlayers || Time.time >= _giveUpTime;
            if (!_hasBegun)
                return;
        }

        for (int i = _waiting.Count - 1; i >= 0; i--)
        {
            NetworkConnection connection = _waiting[i];
            if (!_roster.TryGetInfo(connection, out PlayerInfoBroadcast info))
                continue;

            _waiting.RemoveAt(i);
            if (connection.IsActive)
                SpawnPlayer(connection, info);
        }
    }

    private int CountReady()
    {
        int count = 0;
        foreach (NetworkConnection connection in _waiting)
        {
            if (_roster.TryGetInfo(connection, out _))
                count++;
        }
        return count;
    }

    private void SpawnPlayer(NetworkConnection connection, PlayerInfoBroadcast info)
    {
        bool isTeam1 = IsTeam1Smaller();
        _teams[connection] = isTeam1;

        // The team spawn lists are only used if the goals have no spawn positions.
        Transform spawn = null;
        if (ScoreManager.instance == null || !ScoreManager.instance.TryGetSpawnPoint(isTeam1, out spawn))
        {
            spawn = isTeam1
                ? _team1Spawns[_nextTeam1Spawn++ % _team1Spawns.Length]
                : _team2Spawns[_nextTeam2Spawn++ % _team2Spawns.Length];
        }

        NetworkObject player = _manager.GetPooledInstantiated(_playerPrefab, spawn.position, spawn.rotation, true);
        player.GetComponent<PlayerHealth>().isTeam1 = isTeam1;
        player.GetComponent<PlayerName>().SetName(info.Name);
        _manager.ServerManager.Spawn(player, connection, gameObject.scene);
    }

    private bool IsTeam1Smaller()
    {
        int difference = 0;
        foreach (bool isTeam1 in _teams.Values)
            difference += isTeam1 ? 1 : -1;
        return difference <= 0;
    }
}
