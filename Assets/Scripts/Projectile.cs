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

    private void Awake()
    {
        _rb = GetComponent<Rigidbody>();
    }

    /// <summary>
    /// Call on the server after Instantiate, once direction is set, and before Spawn.
    /// </summary>
    public void Launch(bool team1)
    {
        isTeam1 = team1;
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

    private void Expire()
    {
        Despawn();
    }

    private void OnCollisionEnter(Collision collision)
    {
        // One physics step can report several collisions; only the first counts.
        if (!IsServerInitialized || _hasHit) return;
        _hasHit = true;

        if(collision.gameObject.TryGetComponent<PlayerHealth>(out PlayerHealth pHealth))
        {
            if(pHealth.isTeam1 != isTeam1)
            {
                pHealth.IncrementHealth(-_damage);
            }
        }

        Despawn();
    }
}
