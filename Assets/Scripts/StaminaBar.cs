using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Shows a player's sprint stamina on a slider. Stamina only exists on the owner's client,
/// so this belongs in the local player's HUD.
/// </summary>
public class StaminaBar : MonoBehaviour
{
    [SerializeField] private Slider _slider;

    private PlayerMovement _movement;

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

        // A slider's fill keeps a small minimum width, so hide it when there is no stamina left.
        if (_slider.fillRect != null)
            _slider.fillRect.gameObject.SetActive(stamina > 0f);
    }
}
