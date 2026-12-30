using System;
using UnityEngine;
using FishNet.Object;

/// <summary>
/// Base for player abilities. The owner requests a use; the server checks the cooldown
/// and runs the ability.
/// </summary>
public abstract class AbilityBase : NetworkBehaviour
{
    [Tooltip("Seconds between uses.")]
    [Min(0f)] public float cooldownMax = 1f;

    // Kept separate because the host is both owner and server.
    private float _nextLocalUse;
    private float _nextServerUse;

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

        _nextLocalUse = Time.time + cooldownMax;
        Used?.Invoke();
        UseServerRpc(aimPoint);
    }

    [ServerRpc]
    private void UseServerRpc(Vector3 aimPoint)
    {
        // The local check only saves requests; this is the one that counts.
        if (Time.time < _nextServerUse)
            return;

        _nextServerUse = Time.time + cooldownMax;
        OnUse(aimPoint);
    }

    /// <summary>
    /// What the ability does. Runs on the server only.
    /// </summary>
    protected abstract void OnUse(Vector3 aimPoint);
}
