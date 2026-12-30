using System.Text.RegularExpressions;
using UnityEditor;

/// <summary>
/// Turns on Loop Time for the continuous animations (idle, walk, sprint...) of every
/// character-*.fbx in Assets/3DModels, including ones added later.
/// Clips edited by hand in a model's Animation tab are left alone.
/// </summary>
public class CharacterAnimationImporter : AssetPostprocessor
{
    // Clips that play once. Everything else is a movement cycle or a held pose.
    private static readonly Regex OneShot = new(@"^(jump|die|pick-up|emote-.*|attack-.*|interact-.*|.*-shoot)$");
    private static readonly Regex Character = new(@"^Assets/3DModels/.*/character-[^/]*\.fbx$", RegexOptions.IgnoreCase);

    // Increase after changing the rules above, so Unity reimports the models.
    public override uint GetVersion() => 1;

    private void OnPreprocessAnimation()
    {
        var importer = (ModelImporter)assetImporter;
        if (!Character.IsMatch(assetPath) || importer.clipAnimations.Length > 0)
            return;

        ModelImporterClipAnimation[] clips = importer.defaultClipAnimations;
        foreach (ModelImporterClipAnimation clip in clips)
            clip.loopTime = !OneShot.IsMatch(clip.name);
        importer.clipAnimations = clips;
    }
}
