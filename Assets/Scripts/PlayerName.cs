using FishNet.Object;
using FishNet.Object.Synchronizing;
using TMPro;
using UnityEngine;

/// <summary>
/// Shows the player's name above their health bar on everyone else's screen.
/// </summary>
public class PlayerName : NetworkBehaviour
{
    [SerializeField] private TMP_Text _label;

    private readonly SyncVar<string> _name = new("");
    private string _startName = "";

    public string Name => _name.Value;

    private void Awake()
    {
        // Players choose their names, so don't let them use formatting tags.
        _label.richText = false;
        _name.OnChange += (_, _, _) => Refresh();
    }

    /// <summary>
    /// Call on the server before spawning the player.
    /// </summary>
    public void SetName(string playerName) => _startName = playerName;

    public override void OnStartServer() => _name.Value = _startName;

    public override void OnStartClient() => Refresh();

    private void Refresh() => _label.text = _name.Value;
}
