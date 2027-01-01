using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A temporary buff or debuff, such as a slow. Effects that only change stats need no code: create
/// one of these and fill in its modifiers. For new behaviour, inherit from this and override the
/// events you need.
/// Each player gets their own copy of the asset for every stack, so fields can safely hold
/// per-player state.
/// </summary>
[CreateAssetMenu(menuName = "Effects/Stat Effect")]
public class Effect : ScriptableObject
{
    [SerializeField] private string _displayName;
    [SerializeField, TextArea] private string _description;
    [SerializeField] private Sprite _icon;
    [Tooltip("Seconds it lasts.")]
    [SerializeField, Min(0.1f)] private float _duration = 3f;
    [Tooltip("How many can be on one player at once. Applying it again at the limit restarts the one closest to ending.")]
    [SerializeField, Min(1)] private int _maxStacks = 1;
    [Tooltip("Seconds between OnTick calls, e.g. for healing over time. 0 means never.")]
    [SerializeField, Min(0f)] private float _tickInterval;
    [SerializeField] private List<StatModifier> _modifiers = new();

    private Effect _asset;

    public string DisplayName => _displayName;
    public string Description => _description;
    public Sprite Icon => _icon;
    public float Duration => _duration;
    public int MaxStacks => _maxStacks;
    public float TickInterval => _tickInterval;
    public IReadOnlyList<StatModifier> Modifiers => _modifiers;

    /// <summary>
    /// The asset in the library that this was copied from, or this effect itself if it isn't a copy.
    /// </summary>
    public Effect Asset => _asset != null ? _asset : this;

    /// <summary>
    /// The player this is affecting. Use Owner.GetComponent to reach the rest of the player.
    /// Null on the asset itself.
    /// </summary>
    public PlayerEffects Owner { get; private set; }

    /// <summary>
    /// Who caused this, e.g. to credit them with damage. Null if it wasn't a player or they have left.
    /// </summary>
    public PlayerStats Source { get; private set; }

    /// <summary>
    /// Seconds until this ends. Correct on every machine, e.g. for UI.
    /// </summary>
    public float TimeRemaining => Owner == null ? 0f : Owner.SecondsUntil(EndTick);

    // These are managed by PlayerEffects. Times are in network ticks, which every machine shares.
    internal int InstanceId { get; private set; }
    internal uint EndTick { get; private set; }
    internal uint StartTick { get; set; }
    internal int TimesTicked { get; set; }

    /// <summary>
    /// Makes a player's own copy of this effect. Only PlayerEffects should call this.
    /// </summary>
    internal Effect CreateCopy(PlayerEffects owner, ActiveEffect active)
    {
        Effect copy = Instantiate(Asset);
        copy.name = Asset.name; // Otherwise it ends in "(Clone)".
        copy._asset = Asset;
        copy.Owner = owner;
        copy.InstanceId = active.InstanceId;
        copy.Restart(active);
        return copy;
    }

    internal void Restart(ActiveEffect active)
    {
        Source = active.Source;
        EndTick = active.EndTick;
    }

    /// <summary>
    /// The effect started. Not called when it is only restarted. Runs on every machine.
    /// </summary>
    public virtual void OnApplied() { }

    /// <summary>
    /// The effect ran out or was removed, or the player died or is leaving. Runs on every machine.
    /// </summary>
    public virtual void OnRemoved() { }

    /// <summary>
    /// Called every tick interval while the effect lasts, first one interval after it starts. Server only.
    /// </summary>
    public virtual void OnTick() { }
}
