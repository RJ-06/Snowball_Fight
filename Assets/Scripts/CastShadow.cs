using UnityEngine;

/// <summary>
/// Places a blob shadow directly below the player, showing where they will land.
/// Runs for every player on every client; it is purely visual, so nothing is networked.
/// </summary>
public class CastShadow : MonoBehaviour
{
    [Tooltip("Sprite object used as the shadow. Its scale in the prefab is its size when standing on the ground.")]
    [SerializeField] private GameObject _shadowSprite;
    [Tooltip("Where the downward ray starts. Keep it inside the player's collider so the ray ignores that collider.")]
    [SerializeField] private Transform _raycastShootPos;
    [Tooltip("Layers the shadow can land on.")]
    [SerializeField] private LayerMask _groundLayers = Physics.DefaultRaycastLayers;
    [Tooltip("How far down to look for ground. The shadow is hidden if there is none.")]
    [SerializeField, Min(0f)] private float _maxRayDistance = 50f;
    [Tooltip("Height above the ground at which the shadow reaches its smallest size.")]
    [SerializeField, Min(0.01f)] private float _minScaleHeight = 10f;
    [Tooltip("Smallest size, as a fraction of the size on the ground.")]
    [SerializeField, Range(0f, 1f)] private float _minScale = 0.3f;
    [Tooltip("Gap between the shadow and the surface, to prevent flickering.")]
    [SerializeField, Min(0f)] private float _surfaceOffset = 0.02f;

    private Transform _shadow;
    private Vector3 _groundedScale;

    private void Awake()
    {
        _shadow = _shadowSprite.transform;
        _groundedScale = _shadow.localScale;
    }

    // LateUpdate so the player has finished moving this frame.
    private void LateUpdate()
    {
        Vector3 origin = _raycastShootPos.position;
        bool hasGround = Physics.Raycast(origin, Vector3.down, out RaycastHit hit,
            _maxRayDistance, _groundLayers, QueryTriggerInteraction.Ignore);

        _shadowSprite.SetActive(hasGround);
        if (!hasGround)
            return;

        // Lay the sprite flat against the surface, including slopes.
        _shadow.SetPositionAndRotation(
            hit.point + hit.normal * _surfaceOffset,
            Quaternion.LookRotation(-hit.normal, transform.forward));

        // Measure from the player's feet, not from where the ray starts.
        float height = transform.position.y - hit.point.y;
        _shadow.localScale = _groundedScale * Mathf.Lerp(1f, _minScale, height / _minScaleHeight);
    }
}
