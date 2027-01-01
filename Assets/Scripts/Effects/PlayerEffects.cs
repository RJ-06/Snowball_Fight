using System;
using System.Collections.Generic;
using UnityEngine;
using FishNet.Object;
using FishNet.Object.Synchronizing;

/// <summary>
/// What is sent over the network for each effect on a player.
/// </summary>
public struct ActiveEffect
{
    public int EffectId;
    public int InstanceId; // Tells stacks of the same effect apart.
    public uint EndTick;
    public PlayerStats Source;
}

/// <summary>
/// The temporary effects on a player. Only the server applies and ends them; the list is synced,
/// and every machine makes its own copies of the effects in it. Their stat changes are included in
/// <see cref="PlayerPerks.GetStat"/>.
/// </summary>
[RequireComponent(typeof(PlayerHealth))]
public class PlayerEffects : NetworkBehaviour
{
    [SerializeField] private EffectLibrary _library;
    [Tooltip("The effects on this player now. Only for viewing during play; changes here do nothing.")]
    [SerializeField] private List<Effect> _effects = new();

    private readonly SyncList<ActiveEffect> _active = new();
    private PlayerHealth _health;
    private int _nextInstanceId;

    /// <summary>
    /// The effects on this player, oldest first, with one entry per stack. Correct on every machine.
    /// </summary>
    public IReadOnlyList<Effect> Effects => _effects;

    /// <summary>
    /// Raised on the server and every client when effects start or end, but not when one is restarted.
    /// </summary>
    public event Action EffectsChanged;

    private void Awake()
    {
        _health = GetComponent<PlayerHealth>();
        _effects.Clear();
        _active.OnChange += (_, _, _, _, _) => MatchEffectsToActive();

        if (_library == null)
            Debug.LogError($"{name} has no effect library. Assign one in PlayerEffects.", this);
    }

    public override void OnStartServer() => _active.Clear();

    public override void OnStopNetwork()
    {
        while (_effects.Count > 0)
            RemoveCopy(_effects.Count - 1);
    }

    private void Update()
    {
        if (!IsServerStarted)
            return;

        uint now = TimeManager.Tick;

        // Before ending anything, so an effect still gets a tick that falls on its last moment.
        // The count is checked each time because a tick can kill the player, which clears the list.
        for (int i = _effects.Count - 1; i >= 0; i--)
        {
            if (i >= _effects.Count)
                continue;

            Effect effect = _effects[i];
            if (effect.TickInterval <= 0f)
                continue;

            // Measured from the start, or rounding each interval to whole network ticks would add up.
            if (now < effect.StartTick + GetTicks(effect.TickInterval * (effect.TimesTicked + 1)))
                continue;

            effect.TimesTicked++;
            effect.OnTick();
        }

        for (int i = _active.Count - 1; i >= 0; i--)
        {
            if (i < _active.Count && now >= _active[i].EndTick)
                _active.RemoveAt(i);
        }
    }

    /// <summary>
    /// Puts an effect on this player. Does nothing if they are dead.
    /// </summary>
    /// <param name="source">Who caused it, or null if it wasn't a player.</param>
    [Server]
    public void ApplyEffect(Effect effect, PlayerStats source = null)
    {
        int id = _library.GetId(effect);
        if (id < 0)
        {
            Debug.LogError($"{(effect == null ? "An empty effect" : effect.name)} can't be applied because it isn't in {_library.name}.", this);
            return;
        }

        if (_health.IsDead)
            return;

        var applied = new ActiveEffect
        {
            EffectId = id,
            EndTick = TimeManager.Tick + GetTicks(effect.Duration),
            Source = source,
        };

        int stacks = 0;
        int endsFirst = -1;
        for (int i = 0; i < _active.Count; i++)
        {
            if (_active[i].EffectId != id)
                continue;

            stacks++;
            if (endsFirst < 0 || _active[i].EndTick < _active[endsFirst].EndTick)
                endsFirst = i;
        }

        if (stacks < effect.MaxStacks)
        {
            applied.InstanceId = _nextInstanceId++;
            _active.Add(applied);
        }
        else
        {
            applied.InstanceId = _active[endsFirst].InstanceId;
            _active[endsFirst] = applied;
        }
    }

    /// <summary>
    /// Puts an effect on every living player on one team within a distance of a point.
    /// </summary>
    /// <param name="onTeam1">Which team to affect. Use the source's own team for a buff, or the other for a debuff.</param>
    /// <param name="source">Who caused it, or null. They are affected too if they are on that team.</param>
    public static void ApplyInRadius(Effect effect, Vector3 center, float radius, bool onTeam1, PlayerStats source = null)
    {
        foreach (PlayerEffects player in FindObjectsByType<PlayerEffects>())
        {
            bool inRange = (player.transform.position - center).sqrMagnitude <= radius * radius;
            if (inRange && player._health.isTeam1 == onTeam1)
                player.ApplyEffect(effect, source);
        }
    }

    /// <summary>
    /// Ends every stack of an effect early.
    /// </summary>
    [Server]
    public void RemoveEffect(Effect effect)
    {
        int id = _library.GetId(effect);
        for (int i = _active.Count - 1; i >= 0; i--)
        {
            if (i < _active.Count && _active[i].EffectId == id)
                _active.RemoveAt(i);
        }
    }

    [Server]
    public void ClearEffects() => _active.Clear();

    /// <summary>
    /// How many stacks of an effect are on the player.
    /// </summary>
    public int CountOf(Effect effect)
    {
        int count = 0;
        foreach (Effect current in _effects)
        {
            if (current.Asset == effect.Asset)
                count++;
        }
        return count;
    }

    internal float SecondsUntil(uint tick)
    {
        uint now = TimeManager.Tick;
        return tick <= now ? 0f : (float)TimeManager.TicksToTime(tick - now);
    }

    private uint GetTicks(float seconds) => Math.Max(1u, TimeManager.TimeToTicks(seconds));

    // Only changes what differs, so the other effects keep their state. That also makes it safe to
    // run twice, as FishNet raises OnChange on the host once as server and once as client.
    private void MatchEffectsToActive()
    {
        bool changed = false;

        for (int i = 0; i < _active.Count; i++)
        {
            ActiveEffect active = _active[i];
            while (i < _effects.Count && _effects[i].InstanceId != active.InstanceId)
            {
                RemoveCopy(i);
                changed = true;
            }

            if (i < _effects.Count)
            {
                _effects[i].Restart(active);
                continue;
            }

            Effect copy = _library.GetEffect(active.EffectId).CreateCopy(this, active);
            copy.StartTick = TimeManager.Tick;
            _effects.Add(copy);
            copy.OnApplied();
            changed = true;
        }

        while (_effects.Count > _active.Count)
        {
            RemoveCopy(_effects.Count - 1);
            changed = true;
        }

        if (changed)
            EffectsChanged?.Invoke();
    }

    private void RemoveCopy(int index)
    {
        Effect copy = _effects[index];
        _effects.RemoveAt(index);
        copy.OnRemoved();
        Destroy(copy);
    }
}
