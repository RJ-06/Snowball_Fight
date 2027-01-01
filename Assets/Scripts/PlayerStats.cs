using System;
using System.Collections.Generic;
using UnityEngine;
using FishNet.Object;
using FishNet.Object.Synchronizing;

/// <summary>
/// Counts a player's kills and deaths, and remembers who has hurt them so a death to the cold can
/// still be credited. Only the server changes anything; the counts are synced to clients.
/// </summary>
public class PlayerStats : NetworkBehaviour
{
    [Tooltip("If this player dies to the cold, the enemy who did the most damage gets the kill, as long as they did at least this much.")]
    [SerializeField, Min(1)] private int _damageForKillCredit = 30;

    private readonly SyncVar<int> _kills = new();
    private readonly SyncVar<int> _deaths = new();

    // Unhealed damage each enemy has done to this player since they last died. Server only.
    private readonly Dictionary<PlayerStats, float> _damageByAttacker = new();

    public int Kills => _kills.Value;
    public int Deaths => _deaths.Value;

    /// <summary>
    /// Raised on the server and every client when kills or deaths change, e.g. for a scoreboard.
    /// On the host it can be raised twice per change.
    /// </summary>
    public event Action StatsChanged;

    private void Awake()
    {
        _kills.OnChange += (_, _, _) => StatsChanged?.Invoke();
        _deaths.OnChange += (_, _, _) => StatsChanged?.Invoke();
    }

    public override void OnStartServer()
    {
        _kills.Value = 0;
        _deaths.Value = 0;
        _damageByAttacker.Clear();
    }

    /// <summary>
    /// Remembers damage an enemy did to this player.
    /// </summary>
    [Server]
    public void RecordDamage(PlayerStats attacker, int damage)
    {
        _damageByAttacker.TryGetValue(attacker, out float total);
        _damageByAttacker[attacker] = total + damage;
    }

    /// <summary>
    /// Call after this player heals. Healing undoes cold damage first. Once the remembered damage is
    /// more than the health still missing, every attacker's share shrinks to fit.
    /// </summary>
    [Server]
    public void RecordHeal(int missingHealth)
    {
        float total = 0f;
        foreach (float damage in _damageByAttacker.Values)
            total += damage;

        if (total <= missingHealth)
            return;

        float scale = missingHealth / total;
        foreach (PlayerStats attacker in new List<PlayerStats>(_damageByAttacker.Keys))
            _damageByAttacker[attacker] *= scale;
    }

    /// <summary>
    /// Counts a death for this player and a kill for whoever earned it.
    /// </summary>
    /// <param name="finalAttacker">Who landed the killing blow, or null if the cold did.</param>
    [Server]
    public void RecordDeath(PlayerStats finalAttacker)
    {
        _deaths.Value++;

        PlayerStats killer = IsInMatch(finalAttacker) ? finalAttacker : GetTopAttacker();
        if (killer != null)
            killer._kills.Value++;

        _damageByAttacker.Clear();
    }

    // The enemy who did the most damage, or null if nobody did enough.
    private PlayerStats GetTopAttacker()
    {
        PlayerStats top = null;
        float mostDamage = 0f;
        foreach (KeyValuePair<PlayerStats, float> entry in _damageByAttacker)
        {
            if (entry.Value < _damageForKillCredit || entry.Value <= mostDamage || !IsInMatch(entry.Key))
                continue;

            top = entry.Key;
            mostDamage = entry.Value;
        }

        return top;
    }

    // Attackers can disconnect before their target dies.
    private static bool IsInMatch(PlayerStats player) => player != null && player.IsSpawned;
}
