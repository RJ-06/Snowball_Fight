using UnityEngine;
using FishNet.Object;

/// <summary>
/// Creates the screen UI (crosshair, health and stamina bars) for the local player only, and
/// shows the overhead UI on everyone else.
/// </summary>
[RequireComponent(typeof(PlayerHealth))]
[RequireComponent(typeof(PlayerMovement))]
public class PlayerHud : NetworkBehaviour
{
    [Tooltip("Screen UI prefab. Any HealthBar or StaminaBar inside it shows this player's values.")]
    [SerializeField] private GameObject _hudPrefab;

    [Tooltip("World-space UI above this player. Hidden from the player it belongs to.")]
    [SerializeField] private GameObject _overheadUI;

    private GameObject _hud;

    public override void OnStartClient()
    {
        _overheadUI.SetActive(!IsOwner);

        // Every player has this component, so only create our own UI.
        if (!IsOwner)
            return;

        _hud = Instantiate(_hudPrefab);

        PlayerHealth health = GetComponent<PlayerHealth>();
        foreach (HealthBar bar in _hud.GetComponentsInChildren<HealthBar>(true))
            bar.Bind(health);

        PlayerMovement movement = GetComponent<PlayerMovement>();
        foreach (StaminaBar bar in _hud.GetComponentsInChildren<StaminaBar>(true))
            bar.Bind(movement);
    }

    public override void OnStopClient()
    {
        if (_hud != null)
            Destroy(_hud);
    }
}
