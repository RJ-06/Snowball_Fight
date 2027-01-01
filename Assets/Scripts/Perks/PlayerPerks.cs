using System;
using System.Collections.Generic;
using UnityEngine;
using FishNet.Object;
using FishNet.Object.Synchronizing;

/// <summary>
/// The perks a player has collected. Only the server adds or removes them; the list is synced, and
/// every machine makes its own copies of the perks in it.
/// </summary>
[RequireComponent(typeof(PlayerEffects))]
public class PlayerPerks : NetworkBehaviour
{
    [SerializeField] private PerkLibrary _library;
    [Tooltip("Perks every player spawns with. Useful for testing.")]
    [SerializeField] private List<Perk> _startingPerks = new();
    [Tooltip("The perks this player has now. Only for viewing during play; changes here do nothing.")]
    [SerializeField] private List<Perk> _perks = new();

    private readonly SyncList<int> _perkIds = new();
    private PlayerEffects _effects;

    /// <summary>
    /// This player's perks in the order they got them, with one entry per stack. Correct on every machine.
    /// </summary>
    public IReadOnlyList<Perk> Perks => _perks;

    /// <summary>
    /// Raised on the server and every client when perks are added or removed.
    /// </summary>
    public event Action PerksChanged;

    private void Awake()
    {
        _effects = GetComponent<PlayerEffects>();
        _perks.Clear();
        _perkIds.OnChange += (_, _, _, _, _) => MatchPerksToIds();

        if (_library == null)
            Debug.LogError($"{name} has no perk library. Assign one in PlayerPerks.", this);
    }

    public override void OnStartServer()
    {
        _perkIds.Clear();
        foreach (Perk perk in _startingPerks)
            AddPerk(perk);
    }

    public override void OnStopNetwork()
    {
        while (_perks.Count > 0)
            RemoveCopy(_perks.Count - 1);
    }

    /// <summary>
    /// Gives the player a perk. Adding one they already have stacks it.
    /// </summary>
    [Server]
    public void AddPerk(Perk perk)
    {
        int id = _library.GetId(perk);
        if (id < 0)
            Debug.LogError($"{(perk == null ? "An empty perk" : perk.name)} can't be added because it isn't in {_library.name}.", this);
        else
            _perkIds.Add(id);
    }

    /// <summary>
    /// Takes away the newest stack of a perk. Returns false if the player doesn't have it.
    /// </summary>
    [Server]
    public bool RemovePerk(Perk perk)
    {
        int id = _library.GetId(perk);
        for (int i = _perkIds.Count - 1; i >= 0; i--)
        {
            if (_perkIds[i] != id)
                continue;

            _perkIds.RemoveAt(i);
            return true;
        }

        return false;
    }

    [Server]
    public void ClearPerks() => _perkIds.Clear();

    /// <summary>
    /// How many stacks of a perk the player has.
    /// </summary>
    public int CountOf(Perk perk)
    {
        int count = 0;
        foreach (Perk owned in _perks)
        {
            if (owned.Asset == perk.Asset)
                count++;
        }
        return count;
    }

    /// <summary>
    /// Applies every perk and temporary effect to a stat. Flat changes are added first, then each percentage multiplies
    /// the result, so stacking reductions gets close to zero without reaching it.
    /// </summary>
    public float GetStat(StatType stat, float baseValue)
    {
        float flat = 0f;
        float multiplier = 1f;
        foreach (Perk perk in _perks)
            StatModifier.Accumulate(perk.Modifiers, stat, ref flat, ref multiplier);

        // Null until Awake, when there are no effects yet.
        if (_effects != null)
        {
            foreach (Effect effect in _effects.Effects)
                StatModifier.Accumulate(effect.Modifiers, stat, ref flat, ref multiplier);
        }

        return (baseValue + flat) * multiplier;
    }

    // These pass events on to the perks. They use index loops because a perk may add or remove perks.

    [Server]
    public void NotifySnowballThrown(Projectile ball)
    {
        for (int i = 0; i < _perks.Count; i++)
            _perks[i].OnSnowballThrown(ball);
    }

    [Server]
    public void NotifySnowballLanded(Projectile ball, PlayerHealth enemyHit)
    {
        for (int i = 0; i < _perks.Count; i++)
            _perks[i].OnSnowballLanded(ball, enemyHit);
    }

    [Server]
    public void NotifyAbilityUsed(AbilityBase ability)
    {
        for (int i = 0; i < _perks.Count; i++)
            _perks[i].OnAbilityUsed(ability);
    }

    // Only changes what differs, so the other perks keep their state. That also makes it safe to
    // run twice, as FishNet raises OnChange on the host once as server and once as client.
    private void MatchPerksToIds()
    {
        bool changed = false;

        for (int i = 0; i < _perkIds.Count; i++)
        {
            Perk asset = _library.GetPerk(_perkIds[i]);
            while (i < _perks.Count && _perks[i].Asset != asset)
            {
                RemoveCopy(i);
                changed = true;
            }

            if (i == _perks.Count)
            {
                Perk copy = asset.CreateCopy(this);
                _perks.Add(copy);
                copy.OnAdded();
                changed = true;
            }
        }

        while (_perks.Count > _perkIds.Count)
        {
            RemoveCopy(_perks.Count - 1);
            changed = true;
        }

        if (changed)
            PerksChanged?.Invoke();
    }

    private void RemoveCopy(int index)
    {
        Perk copy = _perks[index];
        _perks.RemoveAt(index);
        copy.OnRemoved();
        Destroy(copy);
    }
}
