using FishNet.Object;
using NUnit.Framework;
using System.Collections;
using UnityEngine;

[RequireComponent(typeof(PlayerHealth))]
[RequireComponent(typeof(PlayerPerks))]
public class Hypothermia : NetworkBehaviour
{
    public int hypothermiaDamage = 1;
    public float timeBetweenDamage = 0.5f;

    public float timeToStartHealing = 1f;
    public float healthRecoveryInTorch = 20f;

    private bool _isProtected = false;
    private PlayerHealth _playerHealth => GetComponent<PlayerHealth>();
    private PlayerPerks _perks;
    private float _pendingDamage; // Health is an int, so carry the fraction between ticks.

    private Coroutine _hypothermiaRoutine;
    private Coroutine _healRoutine;

    private void Awake()
    {
        _perks = GetComponent<PlayerPerks>();
    }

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
        StopHealing();
    }

    public bool IsProtected
    {
        get => _isProtected;
        set
        {
            if (_isProtected == value)
                return;

            _isProtected = value;
            StopHealing();

            // Torch triggers also fire on clients, but only the server can change health.
            if (_isProtected && IsServerStarted)
                _healRoutine = StartCoroutine(HealInTorch());
        }
    }

    private void StopHealing()
    {
        if (_healRoutine != null)
            StopCoroutine(_healRoutine);
        _healRoutine = null;
    }

    public void TakeHypothermia() 
    {
        if (_isProtected)
            return;

        _pendingDamage += Mathf.Max(0f, _perks.GetStat(StatType.ColdDamage, hypothermiaDamage));
        int wholeDamage = Mathf.FloorToInt(_pendingDamage);
        if (wholeDamage > 0)
        {
            _playerHealth.IncrementHealth(-wholeDamage);
            _pendingDamage -= wholeDamage;
        }
    }

    IEnumerator RunHypothermia() 
    {
        while (true) 
        {
            TakeHypothermia();
            yield return new WaitForSeconds(timeBetweenDamage);
        }
    }

    // Heals once timeToStartHealing has passed without damage. Any damage restarts the wait.
    IEnumerator HealInTorch() 
    {
        float timeWithoutDamage = 0f;
        float pendingHealth = 0f; // Health is an int, so carry the fraction between frames.
        int lastHealth = _playerHealth.CurrentHealth;

        while (true) 
        {
            yield return null;

            if (_playerHealth.CurrentHealth < lastHealth)
            {
                timeWithoutDamage = 0f;
                pendingHealth = 0f;
            }
            else if (timeWithoutDamage < timeToStartHealing)
            {
                timeWithoutDamage += Time.deltaTime;
            }
            else if (_playerHealth.CurrentHealth < _playerHealth.MaxHealth)
            {
                pendingHealth += _perks.GetStat(StatType.TorchHealing, healthRecoveryInTorch) * Time.deltaTime;
                int wholeHealth = Mathf.FloorToInt(pendingHealth);
                if (wholeHealth > 0)
                {
                    _playerHealth.IncrementHealth(wholeHealth);
                    pendingHealth -= wholeHealth;
                }
            }

            lastHealth = _playerHealth.CurrentHealth;
        }
    }
}
