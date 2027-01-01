using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Shows a player's health on a slider. Works for the HUD and for a world-space bar:
/// placed anywhere under a player it finds that player's health by itself, while UI outside
/// the player calls <see cref="Bind"/>.
/// </summary>
public class HealthBar : MonoBehaviour
{
    [SerializeField] private Slider _slider;

    private PlayerHealth _health;

    private void Awake()
    {
        if (_health == null)
            Bind(GetComponentInParent<PlayerHealth>());
    }

    private void OnDestroy()
    {
        Bind(null);
    }

    /// <summary>
    /// Sets whose health to show. Pass null to stop following a player.
    /// </summary>
    public void Bind(PlayerHealth health)
    {
        if (_health != null)
            _health.HealthChanged -= Refresh;

        _health = health;
        if (_health == null)
            return;

        _health.HealthChanged += Refresh;
        Refresh();
    }

    private void Refresh()
    {
        _slider.normalizedValue = (float)_health.CurrentHealth / _health.MaxHealth;

        // A slider's fill keeps a small minimum width, so hide it when there is no health left.
        if (_slider.fillRect != null)
            _slider.fillRect.gameObject.SetActive(_health.CurrentHealth > 0);
    }
}
