using System.Collections.Generic;
using UnityEngine;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine.InputSystem;

/// <summary>
/// Lets the player grab a nearby object, such as the flag, and carry it until they press grab again or snowballs
/// deal them too much damage.
/// The server decides every grab and drop. Grabbable objects need the grabbable tag, a trigger
/// collider, a NetworkObject and a NetworkTransform.
/// </summary>
[RequireComponent(typeof(PlayerHealth))]
public class HoldObject : NetworkBehaviour
{
    [Tooltip("Snowball damage taken while holding that makes the player drop the object.")]
    [SerializeField, Min(1)] private int _damageCap = 30;
    [SerializeField] private Transform _holdPosition;
    [Tooltip("Tag of the objects that can be grabbed.")]
    [SerializeField] private string _grabbableString = "Grabbable";
    [Tooltip("Seconds after dropping before this player can grab again.")]
    [SerializeField, Min(0f)] private float _timeTillCanGrabAgain = 3f;

    private const float MaxDropDistance = 100f;

    // Server only. Everything currently held, so two players can't hold the same object.
    private static readonly HashSet<NetworkObject> _allHeldObjects = new();

    private readonly SyncVar<NetworkObject> _heldObject = new();

    public bool IsHolding => _heldObject.Value != null;
    private int _damageTakenAtGrab;
    private float _canGrabTime;
    private NetworkObject _objectInRange;

    private PlayerHealth _health;
    private InputAction grabAction;

    private void Awake()
    {
        _health = GetComponent<PlayerHealth>();

        // Project-wide action shared by every player object, so don't enable or disable it here.
        grabAction = InputSystem.actions.FindAction("Player/Grab", throwIfNotFound: true);
    }

    private void OnEnable()
    {
        grabAction.performed += OnGrabPressed;
        _health.HealthChanged += OnHealthChanged;
    }

    private void OnDisable()
    {
        grabAction.performed -= OnGrabPressed;
        _health.HealthChanged -= OnHealthChanged;
    }

    // The player is leaving, so put the object down instead of leaving it marked as held.
    public override void OnStopServer()
    {
        if (IsHolding)
            ReleaseObject(_heldObject.Value);
    }

    // Follows instead of parenting, so the object isn't destroyed along with the player.
    private void LateUpdate()
    {
        if (IsHolding)
            _heldObject.Value.transform.SetPositionAndRotation(_holdPosition.position, _holdPosition.rotation);
    }

    private void OnGrabPressed(InputAction.CallbackContext context)
    {
        if (!IsOwner || Cursor.lockState != CursorLockMode.Locked)
            return;

        if (IsHolding)
            RequestDrop();
        else
            GrabObject();
    }

    [ServerRpc]
    private void RequestDrop()
    {
        DropObject();
    }

    [ServerRpc]
    void GrabObject() 
    {
        if (IsHolding || _objectInRange == null || Time.time < _canGrabTime || _health.CurrentHealth <= 0)
            return;

        // Add returns false if another player is already holding it.
        if (!_allHeldObjects.Add(_objectInRange))
            return;

        _damageTakenAtGrab = _health.SnowballDamageTaken;
        _heldObject.Value = _objectInRange;
    }

    /// <summary>
    /// Puts down whatever is being held, if anything, and starts the cooldown.
    /// </summary>
    [Server]
    public void DropObject() 
    {
        if (!IsHolding)
            return;

        NetworkObject dropped = _heldObject.Value;
        _heldObject.Value = null;
        _canGrabTime = Time.time + _timeTillCanGrabAgain;
        ReleaseObject(dropped);
    }

    private void ReleaseObject(NetworkObject released)
    {
        _allHeldObjects.Remove(released);

        // Place it on the ground below, ignoring itself and any players.
        Vector3 origin = _holdPosition.position + Vector3.up * 0.5f;
        Vector3 dropPoint = _holdPosition.position;
        float nearest = MaxDropDistance;
        foreach (RaycastHit hit in Physics.RaycastAll(origin, Vector3.down, MaxDropDistance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        {
            if (hit.distance >= nearest || hit.transform.IsChildOf(released.transform) || hit.collider.GetComponentInParent<PlayerHealth>() != null)
                continue;

            nearest = hit.distance;
            dropPoint = hit.point;
        }

        released.transform.position = dropPoint;
    }

    // Drops the object at the damage cap, or if the player dies from any cause.
    private void OnHealthChanged()
    {
        // PlayerBody turns the collider off while dead, which skips OnTriggerExit.
        if (_health.IsDead)
            _objectInRange = null;

        if (!IsServerStarted || !IsHolding)
            return;

        int damageWhileHolding = _health.SnowballDamageTaken - _damageTakenAtGrab;
        if (damageWhileHolding >= _damageCap || _health.CurrentHealth <= 0)
            DropObject();
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!other.CompareTag(_grabbableString))
            return;

        _objectInRange = other.GetComponentInParent<NetworkObject>();
        if (_objectInRange == null)
            Debug.LogWarning($"{other.name} can't be grabbed because it has no NetworkObject.", other);
    }

    private void OnTriggerExit(Collider other)
    {
        if (_objectInRange != null && other.GetComponentInParent<NetworkObject>() == _objectInRange)
            _objectInRange = null;
    }
}
