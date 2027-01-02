using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using FishNet.Component.Transforming;
using FishNet.Object;
using FishNet.Object.Synchronizing;

/// <summary>
/// Keeps score, restarts the round after each goal and ends the match. Only the server changes
/// anything; the scores and closed goals are synced to clients.
/// </summary>
public class ScoreManager : NetworkBehaviour
{
    public static ScoreManager instance;

    [Min(1)] public int scoreToWin = 3;
    [Tooltip("Raised for every player when a team wins. Team1Won says which team it was.")]
    public UnityEvent OnWin;

    [Tooltip("Goals on team 1's side. Team 1 spawns at these and team 2 scores in them.")]
    [SerializeField] List<GameObject> _team1Goals;
    [Tooltip("Goals on team 2's side. Team 2 spawns at these and team 1 scores in them.")]
    [SerializeField] List<GameObject> _team2Goals;
    [Tooltip("The flag in the scene.")]
    [SerializeField] NetworkTransform _flag;
    [SerializeField] Transform _flagResetPosition;

    private readonly SyncVar<int> _team1Score = new();
    private readonly SyncVar<int> _team2Score = new();
    // Goals already scored in. Numbered through team 1's list, then team 2's.
    private readonly SyncList<int> _closedGoals = new();

    private int _nextTeam1Spawn;
    private int _nextTeam2Spawn;

    public int team1Score => _team1Score.Value;
    public int team2Score => _team2Score.Value;

    /// <summary>
    /// True from a team winning until ResetScore. Only correct on the server.
    /// </summary>
    public bool IsMatchOver { get; private set; }

    /// <summary>
    /// Which team won. Set for everyone just before OnWin is raised.
    /// </summary>
    public bool Team1Won { get; private set; }

    private void Awake()
    {
        instance = this;
        _closedGoals.OnChange += (_, _, _, _, _) => RefreshGoals();
    }

    /// <summary>
    /// Gives a team a point, then either ends the match or starts the next round.
    /// </summary>
    [Server]
    public void IncrementScore(bool isTeam1) 
    {
        if (IsMatchOver)
            return;

        if (isTeam1)
            _team1Score.Value++;
        else
            _team2Score.Value++;

        if (team1Score >= scoreToWin || team2Score >= scoreToWin)
            Win();
        else
            ResetRound();
    }

    /// <summary>
    /// Turns a goal off for everyone until ResetScore.
    /// </summary>
    [Server]
    public void CloseGoal(GameObject goal)
    {
        int index = _team1Goals.IndexOf(goal);
        if (index < 0)
        {
            index = _team2Goals.IndexOf(goal);
            if (index >= 0)
                index += _team1Goals.Count;
        }

        if (index < 0)
            Debug.LogWarning($"{goal.name} isn't in either of ScoreManager's goal lists, so it can't be closed.", goal);
        else if (!_closedGoals.Contains(index))
            _closedGoals.Add(index);
    }

    /// <summary>
    /// Clears the score and reopens every goal, ready for a new match.
    /// </summary>
    [Server]
    public void ResetScore() 
    {
        _team1Score.Value = 0;
        _team2Score.Value = 0;
        _closedGoals.Clear();
        IsMatchOver = false;
    }

    /// <summary>
    /// Ends the match. The team with the higher score wins.
    /// </summary>
    [Server]
    public void Win() 
    {
        IsMatchOver = true;
        AnnounceWin(team1Score > team2Score);
    }

    /// <summary>
    /// Sends every player back to their team's spawn and the flag to its reset position. Revives dead players
    /// and ends temporary effects.
    /// </summary>
    [Server]
    public void ResetRound()
    {
        foreach (PlayerMovement player in FindObjectsByType<PlayerMovement>())
        {
            // Before moving the flag, or its carrier would take it along.
            if (player.TryGetComponent<HoldObject>(out HoldObject holdObject))
                holdObject.DropObject();

            player.ReturnToSpawn();
            player.GetComponent<PlayerHealth>().Revive();
            player.GetComponent<PlayerEffects>().ClearEffects();
        }

        _flag.transform.SetPositionAndRotation(_flagResetPosition.position, _flagResetPosition.rotation);
        _flag.Teleport(); // Otherwise clients see it slide across the arena.
    }

    /// <summary>
    /// Gets a spawn position around the first goal on the team's own side, or the next one once the other team has
    /// scored in it.
    /// Takes the positions in turn, so teammates don't land on each other. Returns false if there are none.
    /// Only call this on the server.
    /// </summary>
    public bool TryGetSpawnPoint(bool isTeam1, out Transform point)
    {
        foreach (GameObject goal in isTeam1 ? _team1Goals : _team2Goals)
        {
            // Closed goals are inactive.
            Transform[] points = goal.GetComponent<Goal>().SpawnPositions;
            if (!goal.activeSelf || points.Length == 0)
                continue;

            int next = isTeam1 ? _nextTeam1Spawn++ : _nextTeam2Spawn++;
            point = points[next % points.Length];
            return true;
        }

        point = null;
        return false;
    }

    // The winner is sent along because this can arrive before the final score does.
    [ObserversRpc]
    private void AnnounceWin(bool team1Won)
    {
        Team1Won = team1Won;
        OnWin.Invoke();
    }

    private void RefreshGoals()
    {
        for (int i = 0; i < _team1Goals.Count; i++)
            _team1Goals[i].SetActive(!_closedGoals.Contains(i));

        for (int i = 0; i < _team2Goals.Count; i++)
            _team2Goals[i].SetActive(!_closedGoals.Contains(_team1Goals.Count + i));
    }
}
