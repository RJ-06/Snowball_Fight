using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Serialization;
using FishNet.Object;
using FishNet.Object.Synchronizing;

/// <summary>
/// Player health. Only the server changes it; the SyncVar sends the value to clients.
/// </summary>
[RequireComponent(typeof(PlayerStats))]
[RequireComponent(typeof(PlayerPerks))]
[RequireComponent(typeof(PlayerEffects))]
public class PlayerHealth : NetworkBehaviour
{
    [Tooltip("Which team this player is on. Not synced; MatchSpawner sets it on the server.")]
    public bool isTeam1;
    [Tooltip("Max health before perks and effects.")]
    [SerializeField, Min(1), FormerlySerializedAs("maxHealth")] private int _baseMaxHealth = 100;
    [Tooltip("Seconds between dying and respawning.")]
    [SerializeField, Min(0f)] private float _respawnDelay = 3f;

    // Seconds for a respawning player's new position to reach everyone before they reappear.
    private const float MoveTime = 0.5f;

    private readonly SyncVar<int> _currentHealth = new();
    private Coroutine _respawnRoutine;
    private PlayerStats _stats;
    private PlayerPerks _perks;
    private PlayerEffects _effects;
    private float _pendingHealing; // Health is an int, so carry the fraction between heals.
    private int _lastMaxHealth; // Server only.

    // Found on first use, because a HealthBar can wake up before this and ask for MaxHealth.
    private PlayerPerks Perks => _perks != null ? _perks : _perks = GetComponent<PlayerPerks>();

    public int CurrentHealth => _currentHealth.Value;

    /// <summary>
    /// Max health including perks and effects.
    /// </summary>
    public int MaxHealth => Mathf.Max(1, Mathf.RoundToInt(Perks.GetStat(StatType.MaxHealth, _baseMaxHealth)));

    public bool IsDead => CurrentHealth <= 0;

    /// <summary>
    /// Total snowball damage taken since spawning. Never goes down, so to measure damage over a
    /// period, save it at the start and subtract. Only correct on the server.
    /// </summary>
    public int SnowballDamageTaken { get; private set; }

    /// <summary>
    /// Raised on the server and every client when health changes, including the first value
    /// received on spawn, or when perks or effects may have changed max health. On the host it can be raised twice per change.
    /// </summary>
    public event Action HealthChanged;

    private void Awake()
    {
        _stats = GetComponent<PlayerStats>();
        _effects = GetComponent<PlayerEffects>();
        Perks.PerksChanged += OnStatsChanged;
        _effects.EffectsChanged += OnStatsChanged;
        _currentHealth.OnChange += (_, _, _) => HealthChanged?.Invoke();
    }

    public override void OnStartServer()
    {
        _lastMaxHealth = MaxHealth;
        _currentHealth.Value = _lastMaxHealth;
        SnowballDamageTaken = 0;
    }

    // Extra max health also arrives as current health, so a full player stays full.
    private void OnStatsChanged()
    {
        if (IsServerStarted)
        {
            int maxHealth = MaxHealth;
            int gained = Mathf.Max(0, maxHealth - _lastMaxHealth);
            _lastMaxHealth = maxHealth;

            if (!IsDead)
            {
                _currentHealth.Value = Mathf.Min(CurrentHealth + gained, maxHealth);
                _stats.RecordHeal(maxHealth - CurrentHealth); // Less health may be missing now.
            }
        }

        HealthChanged?.Invoke();
    }

    /// <summary>
    /// Adds to health; pass a negative value for damage. Does nothing once the player is dead.
    /// </summary>
    [Server]
    public void IncrementHealth(int healthChange) => ChangeHealth(healthChange, null);

    // The attacker is whoever caused the change, or null if it wasn't a player.
    private void ChangeHealth(int healthChange, PlayerStats attacker)
    {
        int oldHealth = _currentHealth.Value;
        if (oldHealth <= 0)
            return;

        int maxHealth = MaxHealth;
        if (healthChange > 0)
        {
            _pendingHealing += Mathf.Max(0f, Perks.GetStat(StatType.HealingReceived, healthChange));
            healthChange = Mathf.FloorToInt(_pendingHealing);
            _pendingHealing -= healthChange;
        }

        int newHealth = Mathf.Clamp(oldHealth + healthChange, 0, maxHealth);
        _currentHealth.Value = newHealth;
        Debug.Log(newHealth);

        if (newHealth > oldHealth)
            _stats.RecordHeal(maxHealth - newHealth);
        else if (attacker != null)
            _stats.RecordDamage(attacker, oldHealth - newHealth);

        if (newHealth <= 0)
            Die(attacker);
    }

    /// <summary>
    /// Damages the player and adds to SnowballDamageTaken. Does nothing once the player is dead.
    /// </summary>
    /// <param name="attacker">Who threw the snowball, so they can be credited with a kill.</param>
    [Server]
    public void TakeSnowballDamage(int damage, PlayerStats attacker)
    {
        if (_currentHealth.Value <= 0)
            return;

        // Count it first, so the total is already updated when HealthChanged is raised.
        SnowballDamageTaken += damage;
        ChangeHealth(-damage, attacker);
    }

    [Server]
    private void Die(PlayerStats attacker)
    {
        _stats.RecordDeath(attacker);
        _effects.ClearEffects();
        _respawnRoutine = StartCoroutine(RespawnAfterDelay());
    }

    private IEnumerator RespawnAfterDelay()
    {
        yield return new WaitForSeconds(Mathf.Max(0f, _respawnDelay - MoveTime));

        // Move first, so they aren't alive again where they died.
        GetComponent<PlayerMovement>().ReturnToSpawn();
        Revive();
    }

    /// <summary>
    /// Brings a dead player back at full health, cancelling any respawn still to come. Does nothing to living players.
    /// Move them first: this waits a moment, so nobody sees them reappear where they died.
    /// </summary>
    [Server]
    public void Revive()
    {
        if (!IsDead)
            return;

        if (_respawnRoutine != null)
            StopCoroutine(_respawnRoutine);
        _respawnRoutine = StartCoroutine(ReviveOnceMoved());
    }

    private IEnumerator ReviveOnceMoved()
    {
        yield return new WaitForSeconds(MoveTime);

        _respawnRoutine = null;
        _currentHealth.Value = MaxHealth;
    }
}
