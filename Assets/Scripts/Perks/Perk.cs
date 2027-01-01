using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A passive upgrade. Perks that only change stats need no code: create one of these and fill in
/// its modifiers. For new behaviour, inherit from this and override the events you need.
/// Each player gets their own copy of the asset for every stack, so fields can safely hold
/// per-player state, such as a hit streak.
/// </summary>
[CreateAssetMenu(menuName = "Perks/Stat Perk")]
public class Perk : ScriptableObject
{
    [SerializeField] private string _displayName;
    [SerializeField, TextArea] private string _description;
    [SerializeField] private Sprite _icon;
    [SerializeField] private List<StatModifier> _modifiers = new();

    private Perk _asset;

    public string DisplayName => _displayName;
    public string Description => _description;
    public Sprite Icon => _icon;
    public IReadOnlyList<StatModifier> Modifiers => _modifiers;

    /// <summary>
    /// The asset in the library that this was copied from, or this perk itself if it isn't a copy.
    /// </summary>
    public Perk Asset => _asset != null ? _asset : this;

    /// <summary>
    /// The player who has this perk. Use Owner.GetComponent to reach the rest of the player.
    /// Null on the asset itself.
    /// </summary>
    public PlayerPerks Owner { get; private set; }

    /// <summary>
    /// Makes a player's own copy of this perk. Only PlayerPerks should call this.
    /// </summary>
    public Perk CreateCopy(PlayerPerks owner)
    {
        Perk copy = Instantiate(Asset);
        copy.name = Asset.name; // Otherwise it ends in "(Clone)".
        copy._asset = Asset;
        copy.Owner = owner;
        return copy;
    }

    /// <summary>
    /// The player got this perk. Runs on every machine.
    /// </summary>
    public virtual void OnAdded() { }

    /// <summary>
    /// The player lost this perk or is leaving. Runs on every machine.
    /// </summary>
    public virtual void OnRemoved() { }

    /// <summary>
    /// The player threw a snowball, which can still be changed before it spawns. Server only.
    /// </summary>
    public virtual void OnSnowballThrown(Projectile ball) { }

    /// <summary>
    /// The player's snowball hit something. Runs after its damage is dealt. Server only.
    /// </summary>
    /// <param name="enemyHit">The enemy it hit, who may now be dead, or null if it hit anything else.</param>
    public virtual void OnSnowballLanded(Projectile ball, PlayerHealth enemyHit) { }

    /// <summary>
    /// The player used an ability. Throwing a snowball counts as one. Server only.
    /// </summary>
    public virtual void OnAbilityUsed(AbilityBase ability) { }
}
