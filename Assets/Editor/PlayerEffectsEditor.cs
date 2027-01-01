using UnityEditor;
using UnityEngine;

/// <summary>
/// Lists the effects on a player during play, with the time each has left and who caused it.
/// </summary>
[CustomEditor(typeof(PlayerEffects))]
public class PlayerEffectsEditor : Editor
{
    public override bool RequiresConstantRepaint() => Application.isPlaying;

    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        if (!Application.isPlaying)
            return;

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Active now", EditorStyles.boldLabel);

        var player = (PlayerEffects)target;
        if (player.Effects.Count == 0)
            EditorGUILayout.LabelField("None");

        foreach (Effect effect in player.Effects)
        {
            string source = effect.Source == null ? "no player" : effect.Source.name;
            EditorGUILayout.LabelField(effect.name, $"{effect.TimeRemaining:0.0}s left, from {source}");
        }
    }
}
