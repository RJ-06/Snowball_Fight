using System;
using UnityEngine;

/// <summary>
/// Player stats that perks can change. Base values stay on the component that uses them, which
/// reads the final value with <see cref="PlayerPerks.GetStat"/>.
/// Perk assets save these numbers, so never change or reuse one. Give new stats a new number.
/// </summary>
public enum StatType
{
    MaxHealth = 0,
    [Tooltip("Health regained per second in a torch.")]
    TorchHealing = 1,
    [Tooltip("Health lost to the cold. Lower is better.")]
    ColdDamage = 2,
    SnowballDamage = 3,
    [Tooltip("Seconds between throws. Lower is better.")]
    SnowballCooldown = 4,
    [Tooltip("Seconds between uses of every ability except throwing. Lower is better.")]
    AbilityCooldown = 5,
    [Tooltip("Upward speed of a jump. Height grows faster than this: +10% force is about +21% height.")]
    JumpForce = 6,
    [Tooltip("Use percent, because the base value is negative. Lower percent is floatier.")]
    Gravity = 7,
    StaminaRecovery = 8,
}

/// <summary>
/// One change a perk makes to a stat.
/// </summary>
[Serializable]
public struct StatModifier
{
    public StatType stat;
    [Tooltip("Added to the base value, before any percentages.")]
    public float flat;
    [Tooltip("10 means +10%, -10 means -10%. Percentages from different perks multiply together.")]
    public float percent;
}
