using System;
using UnityEngine;
using FishNet.Object;

/// <summary>
/// Base for player abilities. The owner requests a use; the server checks the cooldown
/// and runs the ability.
/// </summary>
[RequireComponent(typeof(PlayerPerks))]
public abstract class AbilityBase : NetworkBehaviour
{
    [Tooltip("Seconds between uses, before perks.")]
    [Min(0f)] public float cooldownMax = 1f;

    // Kept separate because the host is both owner and server.
    private float _nextLocalUse;
    private float _nextServerUse;
    private PlayerPerks _perks;

    // Found on first use, because an Awake here would be hidden by one in a subclass.
    protected PlayerPerks Perks => _perks != null ? _perks : _perks = GetComponent<PlayerPerks>();

    /// <summary>
    /// The stat that perks change to affect this ability's cooldown.
    /// </summary>
    protected virtual StatType CooldownStat => StatType.AbilityCooldown;

    private float Cooldown => Mathf.Max(0f, Perks.GetStat(CooldownStat, cooldownMax));

    /// <summary>
    /// Seconds until the owner can use this again. Only meaningful for the owner, e.g. for UI.
    /// </summary>
    public float CooldownRemaining => Mathf.Max(0f, _nextLocalUse - Time.time);

    /// <summary>
    /// Raised on the owner when a use is requested, e.g. for animations.
    /// </summary>
    public event Action Used;

    /// <summary>
    /// Requests a use of this ability. Call on the owner.
    /// </summary>
    /// <param name="aimPoint">World position the player is aiming at.</param>
    public void UseAbility(Vector3 aimPoint)
    {
        if (!IsOwner || Time.time < _nextLocalUse)
            return;

        _nextLocalUse = Time.time + Cooldown;
        Used?.Invoke();
        UseServerRpc(aimPoint);
    }

    [ServerRpc]
    private void UseServerRpc(Vector3 aimPoint)
    {
        // The local check only saves requests; this is the one that counts.
        if (Time.time < _nextServerUse)
            return;

        // The owner may have died while the request was on its way.
        if (TryGetComponent<PlayerHealth>(out PlayerHealth health) && health.IsDead)
            return;

        _nextServerUse = Time.time + Cooldown;
        OnUse(aimPoint);
        Perks.NotifyAbilityUsed(this);
    }

    /// <summary>
    /// What the ability does. Runs on the server only.
    /// </summary>
    protected abstract void OnUse(Vector3 aimPoint);
}
