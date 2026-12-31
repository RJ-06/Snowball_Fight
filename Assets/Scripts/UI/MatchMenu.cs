using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The Leave button in a match, shown while the cursor is free (press Escape). Also covers the time
/// before players spawn.
/// </summary>
public class MatchMenu : MonoBehaviour
{
    [SerializeField] private GameObject _panel;
    [SerializeField] private Button _leaveButton;
    [SerializeField] private TMP_Text _waitingText;

    private void Start()
    {
        _leaveButton.onClick.AddListener(() =>
        {
            if (OnlineSession.Instance != null)
                OnlineSession.Instance.Leave();
        });
    }

    private void Update()
    {
        _panel.SetActive(Cursor.lockState != CursorLockMode.Locked);

        // The only camera belongs to our player.
        _waitingText.enabled = Camera.main == null;
    }
}
