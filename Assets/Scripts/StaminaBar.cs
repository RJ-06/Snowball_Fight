using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Shows a player's sprint stamina on a slider. Stamina only exists on the owner's client,
/// so this belongs in the local player's HUD.
/// </summary>
public class StaminaBar : MonoBehaviour
{
    [SerializeField] private Slider _slider;

    [SerializeField] private Color colorWhileRegular;
    [SerializeField] private Color colorWhileExhausted;

    private PlayerMovement _movement;
    private Image _fillImage;

    private void Awake()
    {
        if (_slider != null && _slider.fillRect != null)
            _fillImage = _slider.fillRect.GetComponent<Image>();
    }

    /// <summary>
    /// Sets whose stamina to show.
    /// </summary>
    public void Bind(PlayerMovement movement)
    {
        _movement = movement;
    }

    // Stamina changes almost every frame, so read it directly rather than using an event.
    private void LateUpdate()
    {
        if (_movement == null)
            return;

        float stamina = _movement.StaminaFraction;
        _slider.normalizedValue = stamina;
        if (_fillImage != null)
            _fillImage.color = _movement.IsExhausted ? colorWhileExhausted : colorWhileRegular;

        // A slider's fill keeps a small minimum width, so hide it when there is no stamina left.
        if (_slider.fillRect != null)
            _slider.fillRect.gameObject.SetActive(stamina > 0f);
    }
}
