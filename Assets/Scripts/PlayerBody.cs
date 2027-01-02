using System.Collections.Generic;
using UnityEngine;
using FishNet.Object;

/// <summary>
/// Takes the player out of the world while they are dead: hides their model, shadow and overhead
/// UI, and turns off their collider so nothing can touch them. Runs on the server and every client.
/// </summary>
[RequireComponent(typeof(PlayerHealth))]
[RequireComponent(typeof(CharacterController))]
[RequireComponent(typeof(Hypothermia))]
public class PlayerBody : NetworkBehaviour
{
    private readonly List<Renderer> _renderers = new();
    private Canvas[] _canvases;
    private PlayerHealth _health;
    private CharacterController _controller;
    private Hypothermia _hypothermia;

    private void Awake()
    {
        _health = GetComponent<PlayerHealth>();
        _controller = GetComponent<CharacterController>();
        _hypothermia = GetComponent<Hypothermia>();
        _canvases = GetComponentsInChildren<Canvas>(true);

        // Leave out anything the prefab already hides, so respawning doesn't reveal it.
        foreach (Renderer part in GetComponentsInChildren<Renderer>(true))
        {
            if (part.enabled)
                _renderers.Add(part);
        }

        _health.HealthChanged += Refresh;
    }

    // Also covers joining while this player is dead, when no health change is received.
    public override void OnStartClient() => Refresh();

    private void Refresh()
    {
        bool isAlive = !_health.IsDead;
        if (_controller.enabled == isAlive)
            return;

        // Components are switched off rather than objects, because the camera is a child of the
        // player, and other scripts turn the shadow and overhead UI objects on and off.
        foreach (Renderer part in _renderers)
            part.enabled = isAlive;
        foreach (Canvas canvas in _canvases)
            canvas.enabled = isAlive;
        _controller.enabled = isAlive;

        // Turning the collider off skips the torch's OnTriggerExit.
        if (!isAlive)
            _hypothermia.IsProtected = false;
    }
}
