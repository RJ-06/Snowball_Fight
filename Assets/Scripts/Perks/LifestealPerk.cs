using UnityEngine;

/// <summary>
/// Heals the player for part of the damage their snowballs deal to enemies.
/// Every stack heals separately, so two stacks heal twice as much.
/// </summary>
[CreateAssetMenu(menuName = "Perks/Lifesteal Perk")]
public class LifestealPerk : Perk
{
    [Tooltip("How much of a snowball's damage comes back as health. 20 means 20%.")]
    [SerializeField, Min(0f)] private float _lifestealPercent = 20f;

    private float _pendingHealing; // Health is an int, so carry the fraction between hits.

    public override void OnSnowballLanded(Projectile ball, PlayerHealth enemyHit)
    {
        if (enemyHit == null)
            return;

        _pendingHealing += ball.Damage * _lifestealPercent / 100f;
        int wholeHealing = Mathf.FloorToInt(_pendingHealing);
        if (wholeHealing <= 0)
            return;

        _pendingHealing -= wholeHealing;
        Owner.GetComponent<PlayerHealth>().IncrementHealth(wholeHealing);
    }
}
