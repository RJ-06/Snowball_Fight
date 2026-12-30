using FishNet.Component.Animating;
using FishNet.Object;
using UnityEngine;

/// <summary>
/// Animates whichever character model is a child of this player. The owner works out the
/// animation values from its own movement, and the NetworkAnimator (set to Client
/// Authoritative) syncs them to everyone else.
/// To change character, use the Character field in this component's inspector.
/// </summary>
[RequireComponent(typeof(CharacterController))]
[RequireComponent(typeof(PlayerMovement))]
[RequireComponent(typeof(NetworkAnimator))]
public class PlayerAnimator : NetworkBehaviour
{
    [Tooltip("States and transitions, shared by every character.")]
    [SerializeField] private RuntimeAnimatorController _animatorController;
    [Tooltip("The character's own versions of the controller's animations. Filled in when you pick a Character.")]
    [SerializeField] private AnimationClip[] _characterClips;
    [Tooltip("Plays the throw animation when used. Leave empty if unused.")]
    [SerializeField] private AbilityBase _throwAbility;
    [Tooltip("Seconds to blend between standing, walking and sprinting.")]
    [SerializeField, Min(0f)] private float _speedDampTime = 0.1f;
    [Tooltip("Seconds off the ground before falling shows, so small steps don't trigger it.")]
    [SerializeField, Min(0f)] private float _fallDelay = 0.1f;

    // 0 = standing, 1 = walking, 2 = sprinting.
    private static readonly int SpeedParam = Animator.StringToHash("Speed");
    private static readonly int GroundedParam = Animator.StringToHash("Grounded");
    private static readonly int RisingParam = Animator.StringToHash("Rising");
    private static readonly int ThrowParam = Animator.StringToHash("Throw");

    private CharacterController _controller;
    private PlayerMovement _movement;
    private NetworkAnimator _networkAnimator;
    private Animator _animator;
    private float _airTime;

    private void Awake()
    {
        _controller = GetComponent<CharacterController>();
        _movement = GetComponent<PlayerMovement>();
        _networkAnimator = GetComponent<NetworkAnimator>();

        // Set up from code so that swapping the model needs no other changes.
        Transform model = FindCharacter(transform);
        if (model == null)
        {
            Debug.LogError($"{name} has no character model. Pick one in PlayerAnimator.", this);
            enabled = false;
            return;
        }

        // The models are imported without an Animator.
        if (!model.TryGetComponent(out _animator))
            _animator = model.gameObject.AddComponent<Animator>();

        var controller = new AnimatorOverrideController(_animatorController);
        foreach (AnimationClip clip in _characterClips)
            controller[clip.name] = clip;

        _animator.runtimeAnimatorController = controller;
        _animator.applyRootMotion = false; // PlayerMovement moves the player.
        _networkAnimator.SetAnimator(_animator);
    }

    private void OnEnable()
    {
        if (_throwAbility != null)
            _throwAbility.Used += PlayThrow;
    }

    private void OnDisable()
    {
        if (_throwAbility != null)
            _throwAbility.Used -= PlayThrow;
    }

    private void Update()
    {
        // Other players' animations come from their NetworkAnimator.
        if (!IsOwner)
            return;

        Vector3 velocity = _controller.velocity;
        bool rising = !_controller.isGrounded && velocity.y > 0.1f;
        _airTime = _controller.isGrounded ? 0f : _airTime + Time.deltaTime;

        _animator.SetFloat(SpeedParam, GetSpeedLevel(velocity), _speedDampTime, Time.deltaTime);
        _animator.SetBool(RisingParam, rising);
        _animator.SetBool(GroundedParam, !rising && _airTime <= _fallDelay);
    }

    /// <summary>
    /// The child of the player that is a character model, or null.
    /// </summary>
    public static Transform FindCharacter(Transform player)
    {
        foreach (Transform child in player)
        {
            if (IsCharacter(child))
                return child;
        }
        return null;
    }

    /// <summary>
    /// Animations find bones by name, so a model needs the shared skeleton to be animated.
    /// </summary>
    public static bool IsCharacter(Transform model) => model.Find("root/torso") != null;

    /// <summary>
    /// Speed relative to the player's own walk and sprint speeds, so the animations still match
    /// after those are tuned.
    /// </summary>
    private float GetSpeedLevel(Vector3 velocity)
    {
        float speed = new Vector2(velocity.x, velocity.z).magnitude;
        float walk = _movement.WalkSpeed;
        return speed <= walk
            ? speed / Mathf.Max(walk, 0.01f)
            : 1f + Mathf.InverseLerp(walk, _movement.SprintSpeed, speed);
    }

    private void PlayThrow() => _networkAnimator.SetTrigger(ThrowParam);
}
