using UnityEngine;
using FishNet.Object;
using UnityEngine.InputSystem;

/// <summary>
/// Reads the owner's ability input and triggers the matching ability.
/// </summary>
[RequireComponent(typeof(PlayerHealth))]
public class UseAbilities : NetworkBehaviour
{
    public bool isTeam1 => _health.isTeam1;

    [Tooltip("This player's camera. Abilities aim where it points.")]
    [SerializeField] private Transform _camera;
    [Tooltip("Layers the player can aim at.")]
    [SerializeField] private LayerMask _aimLayers = Physics.DefaultRaycastLayers;
    [Tooltip("Furthest away something can be aimed at.")]
    [SerializeField, Min(1f)] private float _maxAimDistance = 100f;
    [Tooltip("Where throws cross the crosshair when nothing is under it. Set this to a typical fighting distance.")]
    [SerializeField, Min(1f)] private float _emptyAimDistance = 20f;

    [Header("Abilities (leave empty if unused)")]
    [SerializeField] private AbilityBase _snowballAbility;
    [SerializeField] private AbilityBase _abilityOne;
    [SerializeField] private AbilityBase _abilityTwo;

    private PlayerHealth _health;
    private InputAction _throwSnowball;
    private InputAction _ability1;
    private InputAction _ability2;
    private bool _cursorWasLocked;

    private void Awake()
    {
        _health = GetComponent<PlayerHealth>();

        // Project-wide actions, which Unity enables automatically. Every player object shares
        // them, so disabling them here would also disable them for the local player.
        _throwSnowball = InputSystem.actions.FindAction("Player/Throw", throwIfNotFound: true);
        _ability1 = InputSystem.actions.FindAction("Player/Ability1", throwIfNotFound: true);
        _ability2 = InputSystem.actions.FindAction("Player/Ability2", throwIfNotFound: true);
    }

    private void Update()
    {
        if (!IsOwner)
            return;

        // CameraControls runs first and may lock the cursor on this very click, so check last
        // frame's state too. Otherwise clicking back into the game would throw a snowball.
        bool isLocked = Cursor.lockState == CursorLockMode.Locked;
        bool canUse = isLocked && _cursorWasLocked;
        _cursorWasLocked = isLocked;
        if (!canUse || _health.IsDead)
            return;

        TryUse(_throwSnowball, _snowballAbility);
        TryUse(_ability1, _abilityOne);
        TryUse(_ability2, _abilityTwo);
    }

    private void TryUse(InputAction action, AbilityBase ability)
    {
        if (ability != null && action.WasPressedThisFrame())
            ability.UseAbility(GetAimPoint());
    }

    /// <summary>
    /// The point in the world at the center of the screen.
    /// </summary>
    private Vector3 GetAimPoint()
    {
        Vector3 forward = _camera.forward;

        // Start level with the player, so things between the camera and the player are ignored.
        float startDistance = Mathf.Max(0f, Vector3.Dot(transform.position - _camera.position, forward));
        Vector3 origin = _camera.position + forward * startDistance;

        Vector3 aimPoint = origin + forward * _emptyAimDistance;
        float nearest = _maxAimDistance;
        foreach (RaycastHit hit in Physics.RaycastAll(origin, forward, _maxAimDistance, _aimLayers, QueryTriggerInteraction.Ignore))
        {
            // Skip our own body and snowballs already in the air.
            if (hit.distance >= nearest || hit.transform.IsChildOf(transform) || hit.collider.TryGetComponent<Projectile>(out _))
                continue;

            nearest = hit.distance;
            aimPoint = hit.point;
        }

        return aimPoint;
    }
}
