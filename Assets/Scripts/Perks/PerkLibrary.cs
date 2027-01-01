using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Every perk in the game. A perk's place in the list is the ID sent over the network, so a perk
/// must be in here before a player can have it.
/// </summary>
[CreateAssetMenu(menuName = "Perks/Perk Library")]
public class PerkLibrary : ScriptableObject
{
    [SerializeField] private List<Perk> _perks = new();

    public IReadOnlyList<Perk> Perks => _perks;

    /// <summary>
    /// The perk's ID, or -1 if it isn't in the library.
    /// </summary>
    public int GetId(Perk perk) => perk == null ? -1 : _perks.IndexOf(perk.Asset);

    public Perk GetPerk(int id) => _perks[id];
}
