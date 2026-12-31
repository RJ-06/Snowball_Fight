using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FishNet.Managing;
using FishNet.Managing.Scened;
using FishNet.Transporting;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using UnityEngine;
using UnitySceneManager = UnityEngine.SceneManagement.SceneManager;

public enum OnlineState
{
    /// <summary>At the start menu.</summary>
    Offline,
    /// <summary>Creating or looking for a room.</summary>
    Connecting,
    /// <summary>In a room, before the match.</summary>
    InRoom,
    /// <summary>Connecting everyone through Relay.</summary>
    Starting,
    InMatch,
    Leaving,
}

/// <summary>
/// The player's connection to other players: finding a room, the room itself, then the match.
/// Rooms are Unity Sessions. Relay and FishNet only run during a match.
/// Lives on the NetworkManager, so it persists between scenes.
/// </summary>
[RequireComponent(typeof(NetworkManager))]
public class OnlineSession : MonoBehaviour
{
    public const int MaxNameLength = 16;

    private const string VersionKey = "version";
    private const string ModeKey = "mode";
    private const string QuickMode = "quick";
    private const string PrivateMode = "private";
    private const string NameKey = "name";
    private const string ReadyKey = "ready";
    private const string NamePref = "PlayerName";

    // Unity limits how often a player can update a room.
    private const int PlayerSaveIntervalMs = 1100;

    [SerializeField, Range(2, 16)] private int _maxPlayers = 6;
    [SerializeField] private string _startScene = "StartScene";
    [SerializeField] private string _roomScene = "SelectLoadout";
    [SerializeField] private string _matchScene = "GameScene";
    [Tooltip("Seconds Quick Play looks for a room before opening one. Random, so players searching together don't all open their own.")]
    [SerializeField] private Vector2 _quickPlaySearchTime = new Vector2(3f, 8f);

    public static OnlineSession Instance { get; private set; }

    public OnlineState State { get; private set; }

    /// <summary>
    /// Why the last attempt failed or the last room ended. Empty if there is nothing to report.
    /// </summary>
    public string Message { get; private set; } = "";

    public event Action StateChanged;

    /// <summary>
    /// Raised when anything about the room changes: players, names, ready states or settings.
    /// </summary>
    public event Action RoomChanged;

    public bool HasRoom => _session != null;
    public bool IsHost => _session != null && _session.IsHost;
    public bool IsQuickPlay => GetRoomValue(ModeKey) == QuickMode;
    public string RoomCode => _session?.Code ?? "";
    public int PlayerCount => _session?.PlayerCount ?? 0;
    public int MaxPlayers => _session?.MaxPlayers ?? _maxPlayers;

    /// <summary>
    /// True from when the host starts the match. The room is locked at that point.
    /// </summary>
    public bool IsStarting => State == OnlineState.Starting || (_session != null && _session.IsLocked);

    public string PlayerName { get; private set; }
    public bool IsReady { get; private set; }

    /// <summary>
    /// How many players the match should wait for. Set on the host when it starts.
    /// </summary>
    public int ExpectedPlayers { get; private set; } = 1;

    // Everything we send to the room goes one at a time, in order.
    private readonly SemaphoreSlim _roomSaveLock = new SemaphoreSlim(1, 1);

    private NetworkManager _manager;
    private FishNetSessionHandler _handler;
    private ISession _session;
    private bool _playerChanged;
    private bool _savingPlayer;

    private void Awake()
    {
        // Loading the start scene again brings a second NetworkManager, which removes itself.
        if (Instance != null)
        {
            enabled = false;
            return;
        }

        Instance = this;
        _manager = GetComponent<NetworkManager>();

        // FishNet only does this during a match, but rooms must keep running too, e.g. while someone
        // switches to a chat to share the code.
        Application.runInBackground = true;

        PlayerName = CleanName(PlayerPrefs.GetString(NamePref, ""));
        if (PlayerName.Length == 0)
            PlayerName = "Player " + UnityEngine.Random.Range(1000, 10000);
    }

    private void Start()
    {
        if (Instance != this)
            return;

        _handler = new FishNetSessionHandler(_manager);
        _manager.ClientManager.OnClientConnectionState += OnClientConnectionState;
    }

    private void OnDestroy()
    {
        if (Instance != this)
            return;

        Instance = null;
        if (_manager != null && _manager.ClientManager != null)
            _manager.ClientManager.OnClientConnectionState -= OnClientConnectionState;
    }

    #region Finding a room
    public void CreateRoom() => EnterRoom(async () =>
        await MultiplayerService.Instance.CreateSessionAsync(CreateRoomOptions(isPrivate: true)));

    public void JoinRoom(string code)
    {
        code = (code ?? "").Trim().ToUpperInvariant();
        if (code.Length == 0)
        {
            Message = "Enter a room code first.";
            StateChanged?.Invoke();
            return;
        }

        EnterRoom(() => MultiplayerService.Instance.JoinSessionByCodeAsync(code,
            new JoinSessionOptions { PlayerProperties = CreatePlayerProperties() }.WithNetworkHandler(_handler)));
    }

    public void QuickPlay() => EnterRoom(() =>
    {
        var search = new QuickJoinOptions
        {
            CreateSession = true,
            Timeout = TimeSpan.FromSeconds(UnityEngine.Random.Range(_quickPlaySearchTime.x, _quickPlaySearchTime.y)),
            Filters = new List<FilterOption>
            {
                new FilterOption(FilterField.StringIndex1, Application.version, FilterOperation.Equal),
                new FilterOption(FilterField.AvailableSlots, "1", FilterOperation.GreaterOrEqual),
                new FilterOption(FilterField.IsLocked, "false", FilterOperation.Equal),
            },
        };
        return MultiplayerService.Instance.MatchmakeSessionAsync(search, CreateRoomOptions(isPrivate: false));
    });

    private async void EnterRoom(Func<Task<ISession>> enter)
    {
        if (State != OnlineState.Offline)
            return;

        Message = "";
        IsReady = false;
        SetState(OnlineState.Connecting);
        try
        {
            await SignInAsync();
            _session = await enter();
        }
        catch (Exception e)
        {
            Debug.LogWarning($"Could not enter a room: {e}");
            Message = Describe(e);
            SetState(OnlineState.Offline);
            return;
        }

        if (this == null)
            return;

        Subscribe(_session);
        if (GetRoomValue(VersionKey) != Application.version)
        {
            Leave("That room is running a different version of the game.");
            return;
        }

        SetState(OnlineState.InRoom);
        UnitySceneManager.LoadScene(_roomScene);
    }

    private SessionOptions CreateRoomOptions(bool isPrivate)
    {
        // No Relay option here: Relay starts with the match.
        return new SessionOptions
        {
            Name = isPrivate ? "Private room" : "Quick Play",
            MaxPlayers = _maxPlayers,
            IsPrivate = isPrivate,
            PlayerProperties = CreatePlayerProperties(),
            SessionProperties = new Dictionary<string, SessionProperty>
            {
                [VersionKey] = new SessionProperty(Application.version, VisibilityPropertyOptions.Public, PropertyIndex.String1),
                [ModeKey] = new SessionProperty(isPrivate ? PrivateMode : QuickMode),
            },
        }.WithNetworkHandler(_handler);
    }

    private static async Task SignInAsync()
    {
        if (UnityServices.State != ServicesInitializationState.Initialized)
        {
            var options = new InitializationOptions();
            string profile = GetProfile();
            if (profile != null)
                options.SetProfile(profile);
            await UnityServices.InitializeAsync(options);
        }

        if (!AuthenticationService.Instance.IsSignedIn)
            await AuthenticationService.Instance.SignInAnonymouslyAsync();
    }

    /// <summary>
    /// Copies of the game on one computer share a sign-in, and a player can't join their own room.
    /// Each editor (e.g. a ParrelSync clone) gets its own; builds can be given one with -profile.
    /// </summary>
    private static string GetProfile()
    {
        string[] args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, "-profile");
        if (index >= 0 && index + 1 < args.Length)
            return args[index + 1];

        return Application.isEditor ? "editor_" + Animator.StringToHash(Application.dataPath).ToString("x8") : null;
    }
    #endregion

    #region In a room
    public void SetPlayerName(string playerName)
    {
        playerName = CleanName(playerName);
        if (playerName.Length == 0 || playerName == PlayerName)
            return;

        PlayerName = playerName;
        PlayerPrefs.SetString(NamePref, playerName);
        SavePlayer();
    }

    public void SetReady(bool ready)
    {
        if (State != OnlineState.InRoom || IsStarting || ready == IsReady)
            return;

        IsReady = ready;
        SavePlayer();
        RoomChanged?.Invoke();
    }

    public IEnumerable<(string name, bool ready, bool isHost)> GetPlayers()
    {
        if (_session == null)
            yield break;

        foreach (IReadOnlyPlayer player in _session.Players)
        {
            bool isLocal = player.Id == _session.CurrentPlayer?.Id;
            yield return (
                isLocal ? PlayerName : CleanName(GetValue(player, NameKey)),
                isLocal ? IsReady : IsPlayerReady(player),
                player.Id == _session.Host);
        }
    }

    public bool AllReady => _session != null && _session.Players.All(IsPlayerReady);

    public string GetRoomValue(string key)
    {
        return _session?.Properties != null && _session.Properties.TryGetValue(key, out SessionProperty property)
            ? property?.Value ?? ""
            : "";
    }

    /// <summary>
    /// Changes a setting everyone in the room can see. Host only.
    /// </summary>
    public void SetRoomValue(string key, string value)
    {
        if (!IsHost)
            return;

        ChangeRoomAndLogErrors(room => room.SetProperty(key, new SessionProperty(value, VisibilityPropertyOptions.Member)));
    }

    private async void ChangeRoomAndLogErrors(Action<IHostSession> change)
    {
        try
        {
            await ChangeRoomAsync(change);
        }
        catch (Exception e)
        {
            Debug.LogWarning($"Could not update the room: {e.Message}");
        }
    }

    /// <summary>
    /// Changes the room and sends it, one change at a time. The change is only made once it is this
    /// one's turn, because updates from Unity overwrite anything that hasn't been sent yet.
    /// </summary>
    private async Task ChangeRoomAsync(Action<IHostSession> change)
    {
        ISession session = _session;
        await _roomSaveLock.WaitAsync();
        try
        {
            if (session != null && session == _session && session.IsHost)
            {
                IHostSession room = session.AsHost();
                change(room);
                await room.SavePropertiesAsync();
            }
        }
        finally
        {
            _roomSaveLock.Release();
        }
    }

    /// <summary>
    /// Sends our name and ready state. Changes made while one is being sent go out together after it.
    /// </summary>
    private async void SavePlayer()
    {
        _playerChanged = true;
        if (_savingPlayer)
            return;

        _savingPlayer = true;
        while (_playerChanged && _session?.CurrentPlayer != null && State == OnlineState.InRoom)
        {
            _playerChanged = false;
            ISession session = _session;
            await _roomSaveLock.WaitAsync();
            try
            {
                if (session != _session)
                    break;

                foreach (KeyValuePair<string, PlayerProperty> property in CreatePlayerProperties())
                    session.CurrentPlayer.SetProperty(property.Key, property.Value);
                await session.SaveCurrentPlayerDataAsync();
            }
            catch (Exception e)
            {
                Debug.LogWarning($"Could not update your player, trying again: {e.Message}");
                _playerChanged = true;
            }
            finally
            {
                _roomSaveLock.Release();
            }

            RoomChanged?.Invoke();
            await Task.Delay(PlayerSaveIntervalMs);
        }
        _savingPlayer = false;
    }

    private Dictionary<string, PlayerProperty> CreatePlayerProperties() => new Dictionary<string, PlayerProperty>
    {
        [NameKey] = new PlayerProperty(PlayerName, VisibilityPropertyOptions.Member),
        [ReadyKey] = new PlayerProperty(IsReady ? "1" : "0", VisibilityPropertyOptions.Member),
    };

    private static bool IsPlayerReady(IReadOnlyPlayer player) => GetValue(player, ReadyKey) == "1";

    private static string GetValue(IReadOnlyPlayer player, string key)
    {
        return player.Properties != null && player.Properties.TryGetValue(key, out PlayerProperty property)
            ? property?.Value ?? ""
            : "";
    }

    /// <summary>
    /// Trims a name to something safe to display.
    /// </summary>
    public static string CleanName(string playerName)
    {
        playerName = new string((playerName ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim();
        return playerName.Length <= MaxNameLength ? playerName : playerName.Substring(0, MaxNameLength).Trim();
    }
    #endregion

    #region Match
    /// <summary>
    /// Locks the room and moves everyone into the match. Host only.
    /// </summary>
    /// <returns>False if it failed, in which case the room is still open.</returns>
    public async Task<bool> StartMatchAsync()
    {
        if (State != OnlineState.InRoom || !IsHost)
            return false;

        ISession session = _session;
        int playerCount = session.PlayerCount;
        Message = "";
        SetState(OnlineState.Starting);
        try
        {
            await ChangeRoomAsync(room => room.IsLocked = true);
            if (session != _session || State != OnlineState.Starting)
                return false;

            // Someone can still get in until the room is locked, and Unity's count can briefly drop by one
            // as it locks. If someone really left, the match stops waiting for them after a while.
            ExpectedPlayers = Mathf.Max(playerCount, session.PlayerCount);

            // Sets up Relay, starts FishNet through our handler, then tells the clients to do the same.
            await session.AsHost().Network.StartRelayNetworkAsync(RelayNetworkOptions.Default);
        }
        catch (Exception e)
        {
            Debug.LogError($"Could not start the match: {e}");
            if (session != _session || State != OnlineState.Starting)
                return false;

            await _handler.StopAsync();
            Message = "Could not start the match. " + Describe(e);
            SetState(OnlineState.InRoom);
            UnlockRoom();
            return false;
        }

        if (session != _session || State != OnlineState.Starting)
            return false;

        LoadMatch();
        return true;
    }

    /// <summary>
    /// Plays on this computer without Unity's services, for testing.
    /// </summary>
    public async void StartLocal(bool asHost)
    {
        if (State != OnlineState.Offline)
            return;

        Message = "";
        ExpectedPlayers = 1;
        SetState(OnlineState.Starting);
        try
        {
            await _handler.StartLocalAsync(asHost);
        }
        catch (Exception e)
        {
            Message = e.Message;
            SetState(OnlineState.Offline);
            return;
        }

        if (asHost)
            LoadMatch();
        else
            SetState(OnlineState.InMatch);
    }

    private void LoadMatch()
    {
        SetState(OnlineState.InMatch);

        // Global, so FishNet also loads it for clients that finish connecting later.
        _manager.SceneManager.LoadGlobalScenes(new SceneLoadData(_matchScene) { ReplaceScenes = ReplaceOption.All });
    }

    private void UnlockRoom()
    {
        ChangeRoomAndLogErrors(room => room.IsLocked = false);
    }

    private void OnClientNetworkState(NetworkState state)
    {
        // The host moves itself along in StartMatchAsync.
        if (IsHost)
            return;

        if (state == NetworkState.Starting && State == OnlineState.InRoom)
            SetState(OnlineState.Starting);
        else if (state == NetworkState.Started && State == OnlineState.Starting)
            SetState(OnlineState.InMatch);
    }

    private void OnClientNetworkFailed(SessionError error)
    {
        if (!IsHost)
            Leave("Could not connect to the host.");
    }

    private void OnClientConnectionState(ClientConnectionStateArgs args)
    {
        if (args.ConnectionState == LocalConnectionState.Stopped && State == OnlineState.InMatch)
            Leave("The host left the match.");
    }
    #endregion

    #region Leaving
    /// <summary>
    /// Leaves whatever we are in and returns to the start scene.
    /// </summary>
    /// <param name="message">What to tell the player, if they didn't choose to leave.</param>
    public async void Leave(string message = "")
    {
        if (State == OnlineState.Offline || State == OnlineState.Leaving)
            return;

        bool endsMatch = IsHost && (State == OnlineState.Starting || State == OnlineState.InMatch);
        ISession session = _session;
        if (session != null)
            Unsubscribe(session);

        Message = message;
        SetState(OnlineState.Leaving);
        await _handler.StopAsync();
        UnitySceneManager.LoadScene(_startScene);

        try
        {
            // Before a match someone else can take over as host, so the room is only deleted during one.
            if (session != null && endsMatch)
                await session.AsHost().DeleteAsync();
            else if (session != null)
                await session.LeaveAsync();
        }
        catch (Exception e)
        {
            // Expected if the room is already gone.
            Debug.Log($"Leaving the room: {e.Message}");
        }

        _session = null;
        IsReady = false;
        SetState(OnlineState.Offline);
    }

    private void Subscribe(ISession session)
    {
        session.Changed += OnSessionChanged;
        session.PlayerPropertiesChanged += OnSessionChanged;
        session.SessionPropertiesChanged += OnSessionChanged;
        session.SessionHostChanged += OnHostChanged;
        session.Deleted += OnRoomClosed;
        session.RemovedFromSession += OnRoomClosed;
        session.Network.StateChanged += OnClientNetworkState;
        session.Network.StartFailed += OnClientNetworkFailed;
    }

    private void Unsubscribe(ISession session)
    {
        session.Changed -= OnSessionChanged;
        session.PlayerPropertiesChanged -= OnSessionChanged;
        session.SessionPropertiesChanged -= OnSessionChanged;
        session.SessionHostChanged -= OnHostChanged;
        session.Deleted -= OnRoomClosed;
        session.RemovedFromSession -= OnRoomClosed;
        session.Network.StateChanged -= OnClientNetworkState;
        session.Network.StartFailed -= OnClientNetworkFailed;
    }

    private void OnSessionChanged() => RoomChanged?.Invoke();

    private void OnHostChanged(string hostId)
    {
        // Unity picks a new host for the room, but FishNet can't carry a match over to them.
        if (State == OnlineState.Starting || State == OnlineState.InMatch)
        {
            Leave("The host left the match.");
            return;
        }

        // The old host may have left partway through starting.
        if (IsHost && _session.IsLocked)
            UnlockRoom();
        RoomChanged?.Invoke();
    }

    private void OnRoomClosed()
    {
        Leave(State == OnlineState.InMatch ? "The host left the match." : "The room was closed.");
    }
    #endregion

    private void SetState(OnlineState state)
    {
        State = state;
        StateChanged?.Invoke();
        RoomChanged?.Invoke();
    }

    private static string Describe(Exception e)
    {
        if (Application.internetReachability == NetworkReachability.NotReachable)
            return "No internet connection.";

        if (e is SessionException session)
        {
            // Unity has no separate error codes for these.
            if (session.Message.IndexOf("full", StringComparison.OrdinalIgnoreCase) >= 0)
                return "That room is full.";
            if (session.Message.IndexOf("locked", StringComparison.OrdinalIgnoreCase) >= 0)
                return "That match has already started.";
            if (session.Message.IndexOf("invalid character", StringComparison.OrdinalIgnoreCase) >= 0)
                return "No room has that code.";

            switch (session.Error)
            {
                case SessionError.SessionNotFound:
                case SessionError.InvalidParameter:
                case SessionError.InvalidSessionIdentifier:
                    return "No room has that code.";
                case SessionError.RateLimitExceeded:
                    return "Too many tries. Wait a moment and try again.";
            }
        }

        return "Could not reach the online service. Try again.";
    }
}
