using UnityEngine;

/// <summary>
/// Throws a snowball from the throw point toward the point the player is aiming at.
/// </summary>
[RequireComponent(typeof(UseAbilities))]
[RequireComponent(typeof(CharacterController))]
[RequireComponent(typeof(PlayerStats))]
public class ShootSnowball : AbilityBase
{
    [Tooltip("Snowball prefab. Needs a NetworkObject and NetworkTransform.")]
    [SerializeField] private Projectile _snowball;
    [Tooltip("Where the snowball appears.")]
    [SerializeField] private Transform _throwPoint;
    [Tooltip("Launch impulse. With a mass of 1, this is the speed in units per second.")]
    [SerializeField, Min(0f)] private float _throwForce = 10f;

    private UseAbilities _abilities;
    private CharacterController _controller;
    private PlayerStats _stats;

    protected override StatType CooldownStat => StatType.SnowballCooldown;

    private void Awake()
    {
        _abilities = GetComponent<UseAbilities>();
        _controller = GetComponent<CharacterController>();
        _stats = GetComponent<PlayerStats>();
    }

    protected override void OnUse(Vector3 aimPoint)
    {
        Projectile ball = Instantiate(_snowball, _throwPoint.position, Quaternion.identity);

        // Otherwise the ball can hit the thrower and despawn immediately.
        Physics.IgnoreCollision(ball.GetComponent<Collider>(), _controller);

        // Aim from the hand, which is below and in front of the camera, and allow for gravity.
        float speed = _throwForce / ball.GetComponent<Rigidbody>().mass;
        Vector3 direction = GetArcDirection(_throwPoint.position, aimPoint, speed);
        ball.Launch(_stats, _abilities.isTeam1, direction, _throwForce);

        ball.Damage = Mathf.RoundToInt(Perks.GetStat(StatType.SnowballDamage, ball.Damage));
        Perks.NotifySnowballThrown(ball);

        Spawn(ball.gameObject);
    }

    /// <summary>
    /// Direction to throw at the given speed so gravity brings the ball down onto the target.
    /// Uses the flatter of the two possible arcs. Out-of-range targets get the best attempt.
    /// </summary>
    private static Vector3 GetArcDirection(Vector3 origin, Vector3 target, float speed)
    {
        Vector3 toTarget = target - origin;
        Vector3 flat = new Vector3(toTarget.x, 0f, toTarget.z);
        float distance = flat.magnitude;
        float gravity = -Physics.gravity.y;

        // Straight up or down, or nothing to compensate for.
        if (distance < 0.01f || gravity <= 0f || speed <= 0f)
            return toTarget.normalized;

        float speedSqr = speed * speed;
        float reach = speedSqr * speedSqr - gravity * (gravity * distance * distance + 2f * toTarget.y * speedSqr);
        float slope = (speedSqr - Mathf.Sqrt(Mathf.Max(0f, reach))) / (gravity * distance);

        return (flat / distance + Vector3.up * slope).normalized;
    }
}
