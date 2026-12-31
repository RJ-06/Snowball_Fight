using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The start scene: Quick Play, open a private room, or join one with its code.
/// </summary>
public class StartMenu : MonoBehaviour
{
    [SerializeField] private Button _quickPlay;
    [SerializeField] private Button _createRoom;
    [SerializeField] private Button _joinRoom;
    [SerializeField] private TMP_InputField _roomCode;
    [Tooltip("Shows progress, and why something failed.")]
    [SerializeField] private TMP_Text _status;

    private OnlineSession _online;

    // Start, so the NetworkManager in this scene has had time to set up or remove itself.
    private void Start()
    {
        _online = OnlineSession.Instance;
        _quickPlay.onClick.AddListener(_online.QuickPlay);
        _createRoom.onClick.AddListener(_online.CreateRoom);
        _joinRoom.onClick.AddListener(JoinRoom);
        _roomCode.onSubmit.AddListener(_ => JoinRoom());
        _online.StateChanged += Refresh;
        Refresh();
    }

    private void OnDestroy()
    {
        if (_online != null)
            _online.StateChanged -= Refresh;
    }

    private void JoinRoom() => _online.JoinRoom(_roomCode.text);

    private void Refresh()
    {
        bool canUse = _online.State == OnlineState.Offline;
        _quickPlay.interactable = canUse;
        _createRoom.interactable = canUse;
        _joinRoom.interactable = canUse;
        _roomCode.interactable = canUse;

        _status.text = _online.State switch
        {
            OnlineState.Connecting => "Connecting...",
            OnlineState.Starting => "Starting...",
            OnlineState.Leaving when _online.Message.Length == 0 => "Leaving...",
            _ => _online.Message,
        };
    }

#if UNITY_EDITOR
    // For testing gameplay with a ParrelSync clone, without a room or an internet connection.
    private void OnGUI()
    {
        if (_online == null || _online.State != OnlineState.Offline)
            return;

        if (GUI.Button(new Rect(10, 10, 120, 28), "Host Local"))
            _online.StartLocal(asHost: true);
        if (GUI.Button(new Rect(10, 44, 120, 28), "Join Local"))
            _online.StartLocal(asHost: false);
    }
#endif
}
