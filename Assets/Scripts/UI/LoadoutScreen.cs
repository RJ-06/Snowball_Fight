using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The room before a match: choose a name, ready up, and see who else is here.
/// </summary>
public class LoadoutScreen : MonoBehaviour
{
    [Header("You")]
    [SerializeField] private TMP_InputField _nameField;
    [SerializeField] private Button _readyButton;
    [SerializeField] private TMP_Text _readyLabel;

    [Header("Room")]
    [SerializeField] private TMP_Text _playerCount;
    [SerializeField] private TMP_Text _timer;
    [SerializeField] private TMP_Text _playerList;
    [SerializeField] private Button _leaveButton;

    [Header("Private rooms only")]
    [SerializeField] private Button _startButton;
    [SerializeField] private TMP_Text _roomCode;
    [Tooltip("Copies the room code.")]
    [SerializeField] private Button _copyButton;

    private OnlineSession _online;
    private MatchStartRules _rules;

    private void Start()
    {
        _online = OnlineSession.Instance;
        if (_online == null)
        {
            Debug.LogWarning("There is no room. Press Play from StartScene instead.", this);
            enabled = false;
            return;
        }

        _rules = _online.GetComponent<MatchStartRules>();

        _nameField.characterLimit = OnlineSession.MaxNameLength;
        _nameField.text = _online.PlayerName;
        _playerList.richText = false; // Players choose their names.

        _nameField.onEndEdit.AddListener(ChangeName);
        _readyButton.onClick.AddListener(() => _online.SetReady(!_online.IsReady));
        _startButton.onClick.AddListener(_rules.TryStart);
        _copyButton.onClick.AddListener(() => GUIUtility.systemCopyBuffer = _online.RoomCode);
        _leaveButton.onClick.AddListener(() => _online.Leave());

        _online.RoomChanged += Refresh;
        Refresh();
    }

    private void OnDestroy()
    {
        if (_online != null)
            _online.RoomChanged -= Refresh;
    }

    private void Update() => _timer.text = GetTimerText();

    private void ChangeName(string playerName)
    {
        _online.SetPlayerName(playerName);
        _nameField.text = _online.PlayerName; // Puts back the old name if the new one was blank.
    }

    private void Refresh()
    {
        if (!_online.HasRoom)
            return;

        bool canChange = _online.State == OnlineState.InRoom && !_online.IsStarting;
        bool isPrivate = !_online.IsQuickPlay;

        _nameField.interactable = canChange;
        _readyButton.interactable = canChange;
        _readyLabel.text = _online.IsReady ? "Unready" : "Ready";
        _leaveButton.interactable = _online.State != OnlineState.Leaving;

        _startButton.gameObject.SetActive(isPrivate && _online.IsHost);
        _startButton.interactable = _rules.CanStart;
        _roomCode.gameObject.SetActive(isPrivate);
        _roomCode.text = $"Room code: {_online.RoomCode}";
        _copyButton.gameObject.SetActive(isPrivate);

        _playerCount.text = $"{_online.PlayerCount}/{_online.MaxPlayers}";

        var list = new StringBuilder();
        foreach ((string name, bool ready, bool isHost) in _online.GetPlayers())
            list.Append(name).Append(isHost ? " (host)" : "").AppendLine(ready ? " - ready" : "");
        _playerList.text = list.ToString();
    }

    private string GetTimerText()
    {
        if (!_online.HasRoom)
            return "";
        if (_online.IsStarting || _online.State == OnlineState.InMatch)
            return "Starting...";
        if (_online.Message.Length > 0)
            return _online.Message;
        if (_rules.IsCountingDown)
            return $"Starting in {Mathf.CeilToInt(_rules.SecondsLeft)}";
        if (_online.IsQuickPlay && _online.PlayerCount < _rules.MinPlayers)
            return $"Waiting for players ({_online.PlayerCount} of {_rules.MinPlayers} needed)";
        return "";
    }
}
