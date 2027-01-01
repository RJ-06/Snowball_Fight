using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Player stats that perks and effects can change. Base values stay on the component that uses them, which
/// reads the final value with <see cref="PlayerPerks.GetStat"/>.
/// Perk and effect assets save these numbers, so never change or reuse one. Give new stats a new number.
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
    [Tooltip("Walking speed. Sprinting is a multiple of it, so it changes too.")]
    MoveSpeed = 9,
    [Tooltip("How much of any healing the player gets, including from torches. Use percent: -50 halves it.")]
    HealingReceived = 10,
}

/// <summary>
/// One change a perk or effect makes to a stat.
/// </summary>
[Serializable]
public struct StatModifier
{
    public StatType stat;
    [Tooltip("Added to the base value, before any percentages.")]
    public float flat;
    [Tooltip("10 means +10%, -10 means -10%. Percentages from different perks and effects multiply together.")]
    public float percent;

    /// <summary>
    /// Adds these modifiers' changes to one stat onto running totals. Start flat at 0 and multiplier at 1.
    /// </summary>
    public static void Accumulate(IReadOnlyList<StatModifier> modifiers, StatType stat, ref float flat, ref float multiplier)
    {
        foreach (StatModifier modifier in modifiers)
        {
            if (modifier.stat != stat)
                continue;

            flat += modifier.flat;
            multiplier *= Mathf.Max(0f, 1f + modifier.percent / 100f);
        }
    }
}
