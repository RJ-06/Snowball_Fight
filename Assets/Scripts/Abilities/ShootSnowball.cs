using UnityEngine;

/// <summary>
/// Throws a snowball from the throw point toward the point the player is aiming at.
/// </summary>
[RequireComponent(typeof(UseAbilities))]
[RequireComponent(typeof(CharacterController))]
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

    private void Awake()
    {
        _abilities = GetComponent<UseAbilities>();
        _controller = GetComponent<CharacterController>();
    }

    protected override void OnUse(Vector3 aimPoint)
    {
        Projectile ball = Instantiate(_snowball, _throwPoint.position, Quaternion.identity);

        // Otherwise the ball can hit the thrower and despawn immediately.
        Physics.IgnoreCollision(ball.GetComponent<Collider>(), _controller);

        // Aim from the hand rather than the camera, which sits behind and above the player.
        Vector3 direction = aimPoint - _throwPoint.position;
        ball.Launch(_abilities.isTeam1, direction, _throwForce);
        Spawn(ball.gameObject);
    }
}
