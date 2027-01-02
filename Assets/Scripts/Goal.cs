using UnityEngine;

/// <summary>
/// Scores when a player carries the flag in, then closes. Needs a trigger collider, and must be
/// in one of ScoreManager's goal lists.
/// </summary>
public class Goal : MonoBehaviour
{
    [Tooltip("The team that scores by bringing the flag here.")]
    [SerializeField] private bool _isTeam1;
    [Tooltip("Where the team defending this goal spawns while it is their first open goal.")]
    [SerializeField] Transform[] _spawnPositionsAroundGoal;

    public Transform[] SpawnPositions => _spawnPositionsAroundGoal;

    private void OnTriggerEnter(Collider other)
    {
        TryScore(other);
    }

    // Also covers picking the flag up while already inside the goal.
    private void OnTriggerStay(Collider other)
    {
        TryScore(other);
    }

    private void TryScore(Collider other)
    {
        // Triggers also fire on clients, but only the server keeps score.
        ScoreManager scoreManager = ScoreManager.instance;
        if (scoreManager == null || !scoreManager.IsServerStarted || scoreManager.IsMatchOver)
            return;

        // The flag has no Rigidbody, so look for the player carrying it instead.
        if (!other.TryGetComponent<HoldObject>(out HoldObject carrier) || !carrier.IsHolding)
            return;

        if (carrier.GetComponent<PlayerHealth>().isTeam1 != _isTeam1)
            return;

        scoreManager.CloseGoal(gameObject);
        scoreManager.IncrementScore(_isTeam1);
    }
}
