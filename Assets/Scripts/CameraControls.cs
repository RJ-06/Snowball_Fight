using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

/// <summary>
/// Third-person camera. Yaw turns the whole player, so the character always faces where the
/// camera points; pitch orbits only the camera around a pivot above the player.
/// Lives on the player's camera object, which PlayerMovement activates for the owner only.
/// </summary>
[DefaultExecutionOrder(-10)] // Turn the player before PlayerMovement reads its facing.
public class CameraControls : MonoBehaviour
{
    [Tooltip("Root transform of the player. Turned left/right by yaw.")]
    [SerializeField] private Transform _player;

    [Header("Mouse (degrees per pixel moved)")]
    [SerializeField] private float _yawSensitivity = 0.1f;
    [SerializeField] private float _pitchSensitivity = 0.1f;

    [Header("Gamepad stick (degrees per second)")]
    [SerializeField] private float _stickYawSpeed = 180f;
    [SerializeField] private float _stickPitchSpeed = 120f;

    [Header("Pitch")]
    [Tooltip("Furthest the camera can look up. Negative is up; too low puts the camera under the floor.")]
    [SerializeField, Range(-89f, 0f)] private float _minPitch = -15f;
    [Tooltip("Furthest the camera can look down.")]
    [SerializeField, Range(0f, 89f)] private float _maxPitch = 70f;
    [SerializeField] private bool _invertPitch;

    [Header("Orbit")]
    [Tooltip("Point the camera orbits, relative to the player.")]
    [SerializeField] private Vector3 _pivotOffset = new Vector3(0f, 1f, 0f);
    [Tooltip("Distance from the pivot to the camera.")]
    [SerializeField, Min(0f)] private float _distance = 2.75f;

    private InputAction _lookAction;
    private float _yaw;
    private float _pitch;

    private void OnEnable()
    {
        // Project-wide actions (InputSystem_Actions), which Unity enables automatically.
        _lookAction = InputSystem.actions.FindAction("Player/Look", throwIfNotFound: true);

        // Keep the direction the player spawned with.
        _yaw = _player.eulerAngles.y;
        SetCursorLocked(true);
    }

    private void OnDisable()
    {
        _lookAction = null;
        SetCursorLocked(false);
    }

    private void Update()
    {
        UpdateCursorLock();

        if (Cursor.lockState == CursorLockMode.Locked)
            ReadLook();

        _pitch = Mathf.Clamp(_pitch, _minPitch, _maxPitch);

        _player.rotation = Quaternion.Euler(0f, _yaw, 0f);

        // The camera is a child of the player, so it already inherits yaw.
        Quaternion pitchRotation = Quaternion.Euler(_pitch, 0f, 0f);
        transform.SetLocalPositionAndRotation(
            _pivotOffset + pitchRotation * Vector3.back * _distance,
            pitchRotation);
    }

    /// <summary>
    /// Turns the player and camera to face a direction, in degrees.
    /// </summary>
    public void SetYaw(float yaw)
    {
        _yaw = yaw;
    }

    private void ReadLook()
    {
        Vector2 look = _lookAction.ReadValue<Vector2>();

        // Mouse delta is already the movement for this frame; a stick is a rate, so it needs deltaTime.
        bool isPointer = _lookAction.activeControl?.device is Pointer;
        float yawScale = isPointer ? _yawSensitivity : _stickYawSpeed * Time.deltaTime;
        float pitchScale = isPointer ? _pitchSensitivity : _stickPitchSpeed * Time.deltaTime;

        _yaw = Mathf.Repeat(_yaw + look.x * yawScale, 360f);
        // Positive X rotation looks down, so pushing up has to subtract.
        _pitch += look.y * pitchScale * (_invertPitch ? 1f : -1f);
    }

    /// <summary>
    /// Escape frees the cursor; clicking the game (not UI) captures it again.
    /// </summary>
    private void UpdateCursorLock()
    {
        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            SetCursorLocked(false);
        }
        else if (Cursor.lockState != CursorLockMode.Locked
            && Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame
            && !(EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()))
        {
            SetCursorLocked(true);
        }
    }

    private static void SetCursorLocked(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }
}
