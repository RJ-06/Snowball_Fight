using UnityEngine;

/// <summary>
/// Decides when a match starts. The room's host runs the rules; everyone uses this for the timer.
/// Private rooms: the host starts it once everyone is ready.
/// Quick Play: starts by itself after a countdown, or as soon as everyone is ready.
/// </summary>
[RequireComponent(typeof(OnlineSession))]
public class MatchStartRules : MonoBehaviour
{
    private const string CountdownKey = "countdown";

    [Tooltip("Fewest players for a private match.")]
    [SerializeField, Min(1)] private int _minPrivatePlayers = 2;
    [Tooltip("Fewest players for a Quick Play match. The countdown begins once there are this many.")]
    [SerializeField, Min(1)] private int _minQuickPlayers = 4;
    [Tooltip("Seconds Quick Play waits for more players.")]
    [SerializeField, Min(1f)] private float _countdownSeconds = 30f;

    private OnlineSession _online;
    private string _countdown = "";
    private float _endTime;
    private int _lastPlayerCount;
    private bool _startFailed;

    public int MinPlayers => _online.IsQuickPlay ? _minQuickPlayers : _minPrivatePlayers;
    public bool IsCountingDown => _countdown.Length > 0;
    public float SecondsLeft => Mathf.Max(0f, _endTime - Time.realtimeSinceStartup);

    /// <summary>
    /// Whether the host of a private room can start now.
    /// </summary>
    public bool CanStart => _online.State == OnlineState.InRoom && !_online.IsStarting
        && _online.IsHost && !_online.IsQuickPlay
        && _online.PlayerCount >= _minPrivatePlayers && _online.AllReady;

    private void Awake() => _online = GetComponent<OnlineSession>();
    private void OnEnable() => _online.RoomChanged += Evaluate;
    private void OnDisable() => _online.RoomChanged -= Evaluate;

    private void Update()
    {
        if (IsCountingDown && SecondsLeft <= 0f && CanRunQuickPlay() && _online.PlayerCount >= _minQuickPlayers)
            StartMatch();
    }

    /// <summary>
    /// Starts the match if the rules allow it. For the Start button.
    /// </summary>
    public void TryStart()
    {
        if (CanStart)
            StartMatch();
    }

    private void Evaluate()
    {
        if (!_online.HasRoom || _online.State == OnlineState.Leaving)
        {
            _countdown = "";
            _lastPlayerCount = 0;
            _startFailed = false;
            return;
        }

        // The host's own countdown is the real one, even if its last write is still being sent.
        if (!_online.IsHost)
            ReadCountdown();
        if (!CanRunQuickPlay())
            return;

        int players = _online.PlayerCount;
        bool someoneJoined = players > _lastPlayerCount;
        _lastPlayerCount = players;

        if (players < _minQuickPlayers)
        {
            _startFailed = false;
            if (IsCountingDown)
                WriteCountdown(0f);
        }
        else if (_online.AllReady && !_startFailed)
        {
            StartMatch();
        }
        else if (!IsCountingDown)
        {
            WriteCountdown(_countdownSeconds);
        }
        else if (someoneJoined)
        {
            // Whoever just joined only sees what the countdown was when it began.
            WriteCountdown(Mathf.Max(1f, SecondsLeft));
        }
    }

    private bool CanRunQuickPlay() =>
        _online.State == OnlineState.InRoom && _online.IsHost && _online.IsQuickPlay && !_online.IsStarting;

    private async void StartMatch()
    {
        if (await _online.StartMatchAsync())
            return;

        // Everyone may still be ready, so wait out a new countdown rather than retrying at once.
        if (this != null && CanRunQuickPlayAfterFailure())
        {
            _startFailed = true;
            WriteCountdown(_countdownSeconds);
        }
    }

    // The room can still show as locked until the unlock has been sent.
    private bool CanRunQuickPlayAfterFailure() =>
        _online.State == OnlineState.InRoom && _online.IsHost && _online.IsQuickPlay;

    /// <summary>
    /// Shares seconds left rather than an end time, because players' clocks differ. The random part
    /// makes every write different, so restarting at the same number is still noticed.
    /// </summary>
    private void WriteCountdown(float seconds)
    {
        _countdown = seconds > 0f ? $"{Random.Range(0, 100000)}:{Mathf.CeilToInt(seconds)}" : "";
        _endTime = Time.realtimeSinceStartup + seconds;
        _online.SetRoomValue(CountdownKey, _countdown);
    }

    private void ReadCountdown()
    {
        string value = _online.GetRoomValue(CountdownKey);
        if (value == _countdown)
            return;

        _countdown = value;
        int separator = value.IndexOf(':');
        if (separator >= 0 && int.TryParse(value.Substring(separator + 1), out int seconds))
            _endTime = Time.realtimeSinceStartup + seconds;
        else
            _countdown = "";
    }
}
