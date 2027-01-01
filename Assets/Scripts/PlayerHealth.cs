using System;
using System.Collections;
using UnityEngine;
using FishNet.Object;
using FishNet.Object.Synchronizing;

/// <summary>
/// Player health. Only the server changes it; the SyncVar sends the value to clients.
/// </summary>
public class PlayerHealth : NetworkBehaviour
{
    [Tooltip("Which team this player is on. Not synced; MatchSpawner sets it on the server.")]
    public bool isTeam1;
    [Min(1)] public int maxHealth = 100;
    [Tooltip("Seconds between dying and respawning.")]
    [SerializeField, Min(0f)] private float _respawnDelay = 3f;

    private readonly SyncVar<int> _currentHealth = new();
    private Coroutine _respawnRoutine;

    public int CurrentHealth => _currentHealth.Value;
    public bool IsDead => CurrentHealth <= 0;

    /// <summary>
    /// Total snowball damage taken since spawning. Never goes down, so to measure damage over a
    /// period, save it at the start and subtract. Only correct on the server.
    /// </summary>
    public int SnowballDamageTaken { get; private set; }

    /// <summary>
    /// Raised on the server and every client when health changes, including the first value
    /// received on spawn. On the host it can be raised twice per change.
    /// </summary>
    public event Action HealthChanged;

    private void Awake()
    {
        _currentHealth.OnChange += (_, _, _) => HealthChanged?.Invoke();
    }

    public override void OnStartServer()
    {
        _currentHealth.Value = maxHealth;
        SnowballDamageTaken = 0;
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
        Debug.Log(_currentHealth.Value);
        if (_currentHealth.Value <= 0)
            Die();
    }

    /// <summary>
    /// Damages the player and adds to SnowballDamageTaken. Does nothing once the player is dead.
    /// </summary>
    [Server]
    public void TakeSnowballDamage(int damage)
    {
        if (_currentHealth.Value <= 0)
            return;

        // Count it first, so the total is already updated when HealthChanged is raised.
        SnowballDamageTaken += damage;
        IncrementHealth(-damage);
    }

    [Server]
    private void Die()
    {
        _respawnRoutine = StartCoroutine(RespawnAfterDelay());
    }

    private IEnumerator RespawnAfterDelay()
    {
        yield return new WaitForSeconds(_respawnDelay);

        // Move first, so they aren't alive again where they died.
        GetComponent<PlayerMovement>().ReturnToSpawn();
        Revive();
    }

    /// <summary>
    /// Brings a dead player back at full health, cancelling any respawn still to come. Does nothing to living players.
    /// </summary>
    [Server]
    public void Revive()
    {
        if (!IsDead)
            return;

        if (_respawnRoutine != null)
            StopCoroutine(_respawnRoutine);
        _respawnRoutine = null;
        _currentHealth.Value = maxHealth;
    }
}
