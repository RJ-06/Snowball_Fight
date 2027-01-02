using UnityEngine;
using FishNet.Object;

[RequireComponent(typeof(Rigidbody))]
public class Projectile : NetworkBehaviour
{
    public bool isTeam1;
    public Vector3 direction;
    public float projectileForce;
    [Min(0.1f)] public float timeToExpire = 5f;
    [SerializeField, Min(0)] private int _damage = 10;

    private Rigidbody _rb;
    private bool _hasHit;

    /// <summary>
    /// Who threw this, or null if they have left. Server only.
    /// </summary>
    public PlayerStats Thrower { get; private set; }

    /// <summary>
    /// Health this takes from an enemy. Only the server's value matters.
    /// </summary>
    public int Damage
    {
        get => _damage;
        set => _damage = Mathf.Max(0, value);
    }

    private void Awake()
    {
        _rb = GetComponent<Rigidbody>();
    }

    /// <summary>
    /// Call on the server after Instantiate, once direction is set, and before Spawn.
    /// </summary>
    public void Launch(PlayerStats thrower, bool team1, Vector3 dir, float force)
    {
        Thrower = thrower;
        isTeam1 = team1;
        direction = dir;
        projectileForce = force;
        _rb.AddForce(projectileForce * direction.normalized,  ForceMode.Impulse);
    }

    // Server only, so clients never remove the object on their own clock.
    public override void OnStartServer()
    {
        _hasHit = false;
        Invoke(nameof(Expire), timeToExpire);
    }

    public override void OnStopServer()
    {
        CancelInvoke(nameof(Expire));
    }

    // The server decides every hit, so clients only display the ball. Without this, their copy
    // would run its own physics and bump into the thrower, since IgnoreCollision isn't networked.
    public override void OnStartClient()
    {
        if (IsServerInitialized) return; // The host uses the server's copy.

        _rb.isKinematic = true;
        GetComponent<Collider>().enabled = false;
    }

    private void Expire()
    {
        Despawn();
    }

    private void OnCollisionEnter(Collision collision)
    {
        // One physics step can report several collisions; only the first counts.
        if (!IsServerInitialized || _hasHit) return;
        _hasHit = true;

        PlayerHealth enemyHit = null;
        if(collision.gameObject.TryGetComponent<PlayerHealth>(out PlayerHealth pHealth))
        {
            if(pHealth.isTeam1 != isTeam1 && !pHealth.IsDead) // Hitting a body counts as hitting nothing.
            {
                pHealth.TakeSnowballDamage(_damage, Thrower);
                enemyHit = pHealth;
            }
        }

        if (Thrower != null && Thrower.TryGetComponent<PlayerPerks>(out PlayerPerks perks))
            perks.NotifySnowballLanded(this, enemyHit);

        Despawn();
    }
}
