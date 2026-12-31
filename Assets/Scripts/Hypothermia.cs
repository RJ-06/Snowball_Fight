using System.Collections;
using UnityEngine;
using FishNet.Object;

[RequireComponent(typeof(PlayerHealth))]
public class Hypothermia : NetworkBehaviour
{
    public bool isProtected = false;
    public int hypothermiaDamage = 1;
    public float timeBetweenDamage = 0.5f;
    private PlayerHealth _playerHealth => GetComponent<PlayerHealth>();

    private Coroutine _hypothermiaRoutine;

    // Server only, since only the server can change health.
    public override void OnStartServer()
    {
        _hypothermiaRoutine = StartCoroutine(RunHypothermia());
    }

    public override void OnStopServer()
    {
        if (_hypothermiaRoutine != null)
            StopCoroutine(_hypothermiaRoutine);
        _hypothermiaRoutine = null;
    }

    public void TakeHypothermia() 
    {
        if (isProtected)
            return;

        _playerHealth.IncrementHealth(-hypothermiaDamage);

    }

    IEnumerator RunHypothermia() 
    {
        while (true) 
        {
            TakeHypothermia();
            yield return new WaitForSeconds(timeBetweenDamage);
        }
    }
}
