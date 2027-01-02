using FishNet.Component.Transforming;
using FishNet.Connection;
using FishNet.Object;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Client-authoritative player movement. The owner moves their own character and a
/// NetworkTransform (set to Client Authoritative) syncs it to everyone else.
/// </summary>
[RequireComponent(typeof(CharacterController))]
[RequireComponent(typeof(PlayerHealth))]
[RequireComponent(typeof(PlayerPerks))]
public class PlayerMovement : NetworkBehaviour
{
    [Tooltip("Walking speed in units per second.")]
    [SerializeField] private float _moveSpeed = 4f;
    [Tooltip("Speed multiplier while sprinting.")]
    [SerializeField] private float _sprintMultiplier = 1.5f;
    [Tooltip("Stamina meter for sprinting")]
    [SerializeField] private float _maxStamina = 100f;
    [Tooltip("Stamina drained per second while sprinting")]
    [SerializeField] private float _staminaDrain = 10f;
    [Tooltip("Stamina used for jumps after the first")]
    [SerializeField] private float _doubleJumpStaminaCost = 20f;
    [Tooltip("Stamina recovered per second while not sprinting")]
    [SerializeField] private float _staminaRecovery = 5f;
    [Tooltip("Upward velocity applied when jumping.")]
    [SerializeField] private float _jumpForce = 8f;
    [Tooltip("Number of mid-air jumps")]
    [SerializeField] int _jumpCount;
    [Tooltip("Downward acceleration. Should be negative.")]
    [SerializeField] private float _gravity = -20f;
    [Tooltip("This player's camera object. Leave it disabled in the prefab; only the owner's is turned on.")]
    [SerializeField] private GameObject _playerCamera;

    [HideInInspector] public bool isExhausted { get; private set; }

    // Small downward velocity that keeps isGrounded reliable while standing.
    private const float GroundedVelocity = -2f;

    private CharacterController _controller;
    private PlayerHealth _health;
    private PlayerPerks _perks;
    private InputAction _moveAction;
    private InputAction _jumpAction;
    private InputAction _sprintAction;
    private float _verticalVelocity;
    private float _currentStamina;
    private bool _isExhausted;

    private int _currentJumpCount;

    // Server only. Where this player spawned.
    private Vector3 _startPosition;
    private Quaternion _startRotation;

    /// <summary>
    /// Stamina left, from 0 to 1. Only meaningful for the owner, e.g. for UI.
    /// </summary>
    public float StaminaFraction => _currentStamina / _maxStamina;
    public bool IsExhausted => _isExhausted;

    public float WalkSpeed => Mathf.Max(0f, _perks.GetStat(StatType.MoveSpeed, _moveSpeed));
    public float SprintSpeed => WalkSpeed * _sprintMultiplier;

    private void Awake()
    {
        _controller = GetComponent<CharacterController>();
        _health = GetComponent<PlayerHealth>();
        _perks = GetComponent<PlayerPerks>();

        // Project-wide actions (InputSystem_Actions), which Unity enables automatically.
        _moveAction = InputSystem.actions.FindAction("Player/Move", throwIfNotFound: true);
        _jumpAction = InputSystem.actions.FindAction("Player/Jump", throwIfNotFound: true);
        _sprintAction = InputSystem.actions.FindAction("Player/Sprint", throwIfNotFound: true);

        _currentStamina = _maxStamina;
        _currentJumpCount = _jumpCount;
    }

    private void OnEnable()
    {
        // Project-wide actions (InputSystem_Actions), which Unity enables automatically.
        _moveAction.Enable();
        _jumpAction.Enable();
        _sprintAction.Enable();
    }

    private void OnDisable()
    {
        _moveAction.Disable();
        _jumpAction.Disable();
        _sprintAction.Disable();
    }

    public override void OnStartServer()
    {
        _startPosition = transform.position;
        _startRotation = transform.rotation;
    }

    public override void OnStartClient()
    {
        // Every player has a camera and AudioListener, so only use our own.
        _playerCamera.SetActive(IsOwner);
    }

    private void Update()
    {
        // Other players' characters are moved by their NetworkTransform.
        if (!IsOwner)
            return;

        // Dead players can't move, but their stamina still recovers.
        bool canMove = !_health.IsDead;
        Simulate(
            canMove ? _moveAction.ReadValue<Vector2>() : Vector2.zero,
            transform.eulerAngles.y,
            canMove && _jumpAction.WasPressedThisFrame(),
            canMove && _sprintAction.IsPressed(),
            Time.deltaTime);
    }

    /// <summary>
    /// Sends the player to their team's current spawn, or to where they first spawned if it has none.
    /// </summary>
    [Server]
    public void ReturnToSpawn()
    {
        if (ScoreManager.instance != null && ScoreManager.instance.TryGetSpawnPoint(_health.isTeam1, out Transform point))
            TeleportOwner(Owner, point.position, point.rotation);
        else
            TeleportOwner(Owner, _startPosition, _startRotation);
    }

    // The owner controls their own position, so the server has to ask them to move.
    [TargetRpc]
    private void TeleportOwner(NetworkConnection owner, Vector3 position, Quaternion rotation)
    {
        transform.SetPositionAndRotation(position, rotation);
        // Otherwise the CharacterController can move back to its old position. Disabling it instead
        // would skip OnTriggerExit, leaving the player protected by a torch they are no longer near.
        Physics.SyncTransforms();

        _verticalVelocity = 0f;
        _playerCamera.GetComponent<CameraControls>().SetYaw(rotation.eulerAngles.y);
        GetComponent<NetworkTransform>().Teleport(); // Otherwise others see them slide there.
    }

    /// <summary>
    /// Moves the character one step. Takes everything it needs as parameters, so it can be
    /// called from a FishNet [Replicate] method if movement becomes server-authoritative.
    /// </summary>
    private void Simulate(Vector2 input, float yaw, bool jump, bool sprint, float delta)
    {
        if (_controller.isGrounded)
        {
            _currentJumpCount = _jumpCount;
            if (_verticalVelocity < 0f)
                _verticalVelocity = GroundedVelocity;
        }
        if (_currentJumpCount > 0 && jump)
        {
            
            if (_currentJumpCount != _jumpCount)
            {
                if(_currentStamina >= _doubleJumpStaminaCost)
                {
                    _verticalVelocity = _perks.GetStat(StatType.JumpForce, _jumpForce);
                    _currentJumpCount--;
                    _currentStamina -= _doubleJumpStaminaCost;
                }
            }
            else 
            {
                _verticalVelocity = _perks.GetStat(StatType.JumpForce, _jumpForce);
                _currentJumpCount--;
            }
            
        }


        _verticalVelocity += _perks.GetStat(StatType.Gravity, _gravity) * delta;

        // Clamp rather than normalize so analog sticks can still walk slowly.
        input = Vector2.ClampMagnitude(input, 1f);

        // Once empty, sprint must be released first. Otherwise holding it would switch between
        // sprinting and walking every few frames as stamina trickles back.
        if (!sprint && _currentStamina == _maxStamina)
            _isExhausted = false;
        else if (_currentStamina <= 0f)
            _isExhausted = true;
        sprint &= !_isExhausted;

        float speed = sprint ? SprintSpeed : WalkSpeed;

        float staminaChange = sprint ? -_staminaDrain : _perks.GetStat(StatType.StaminaRecovery, _staminaRecovery);
        _currentStamina = Mathf.Clamp(_currentStamina + staminaChange * delta, 0f, _maxStamina);

        // PlayerBody turns the controller off while dead. Don't build up falling speed meanwhile.
        if (!_controller.enabled)
        {
            _verticalVelocity = 0f;
            return;
        }

        Vector3 velocity = Quaternion.Euler(0f, yaw, 0f) * new Vector3(input.x, 0f, input.y) * speed;
        velocity.y = _verticalVelocity;

        _controller.Move(velocity * delta);
    }
}
