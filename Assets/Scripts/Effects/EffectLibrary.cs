using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Every effect in the game. An effect's place in the list is the ID sent over the network, so an
/// effect must be in here before it can be applied.
/// </summary>
[CreateAssetMenu(menuName = "Effects/Effect Library")]
public class EffectLibrary : ScriptableObject
{
    [SerializeField] private List<Effect> _effects = new();

    public IReadOnlyList<Effect> Effects => _effects;

    /// <summary>
    /// The effect's ID, or -1 if it isn't in the library.
    /// </summary>
    public int GetId(Effect effect) => effect == null ? -1 : _effects.IndexOf(effect.Asset);

    public Effect GetEffect(int id) => _effects[id];
}
