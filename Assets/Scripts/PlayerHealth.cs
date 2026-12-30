using UnityEngine;
using FishNet.Object;
using FishNet.Object.Synchronizing;

/// <summary>
/// Player health. Only the server changes it; the SyncVar sends the value to clients.
/// </summary>
public class PlayerHealth : NetworkBehaviour
{
    [Tooltip("Which team this player is on. Not synced, so set it on the server.")]
    public bool isTeam1;
    [Min(1)] public int maxHealth = 100;

    private readonly SyncVar<int> _currentHealth = new();

    public override void OnStartServer()
    {
        _currentHealth.Value = maxHealth;
    }

    /// <summary>
    /// Adds to health; pass a negative value for damage. Does nothing once the player is dead.
    /// </summary>
    [Server]
    public void IncrementHealth(int healthChange)
    {
        if (_currentHealth.Value <= 0)
            return;

        _currentHealth.Value = Mathf.Clamp(_currentHealth.Value + healthChange, 0, maxHealth);
        if (_currentHealth.Value <= 0)
            Die();
    }

    [Server]
    private void Die()
    {
        //TODO
    }
}
