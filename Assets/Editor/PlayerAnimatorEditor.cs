using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Adds a Character picker to PlayerAnimator. Choosing an FBX, or a prefab made from one,
/// swaps the player's model and uses that FBX's own animations.
/// </summary>
[CustomEditor(typeof(PlayerAnimator))]
public class PlayerAnimatorEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawCharacterPicker((PlayerAnimator)target);
        EditorGUILayout.Space();
        DrawDefaultInspector();
    }

    private static void DrawCharacterPicker(PlayerAnimator player)
    {
        Transform model = PlayerAnimator.FindCharacter(player.transform);
        GameObject current = model != null ? PrefabUtility.GetCorrespondingObjectFromSource(model.gameObject) : null;

        // Unity only allows a prefab's children to be replaced while the prefab is open.
        bool canEdit = !Application.isPlaying && !PrefabUtility.IsPartOfAnyPrefab(player);
        using (new EditorGUI.DisabledScope(!canEdit))
        {
            var chosen = (GameObject)EditorGUILayout.ObjectField(
                new GUIContent("Character", "The character model to use. Pick any character FBX or prefab."),
                current, typeof(GameObject), false);

            if (chosen != null && chosen != current)
                SetCharacter(player, chosen);
        }
        if (!canEdit && !Application.isPlaying)
            EditorGUILayout.HelpBox("Open the prefab to change the character.", MessageType.Info);
    }

    /// <summary>
    /// Replaces the player's character model, keeping its position. Can be undone.
    /// </summary>
    public static bool SetCharacter(PlayerAnimator player, GameObject character)
    {
        if (!PlayerAnimator.IsCharacter(character.transform))
        {
            Debug.LogWarning($"{character.name} can't be used: it doesn't have the characters' root/torso skeleton.", character);
            return false;
        }

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Change Character");

        var instance = (GameObject)PrefabUtility.InstantiatePrefab(character, player.transform);
        Undo.RegisterCreatedObjectUndo(instance, "Change Character");
        instance.transform.SetAsFirstSibling();

        // The new model is first, so look for the old one after it.
        Transform old = player.transform.Cast<Transform>().Skip(1).FirstOrDefault(PlayerAnimator.IsCharacter);
        if (old != null)
        {
            instance.transform.SetLocalPositionAndRotation(old.localPosition, old.localRotation);
            instance.transform.localScale = old.localScale;
            Undo.DestroyObjectImmediate(old.gameObject);
        }

        UseClipsFrom(player, character);
        return true;
    }

    /// <summary>
    /// Fills in the player's animations from the FBX that the character was made from.
    /// </summary>
    public static void UseClipsFrom(PlayerAnimator player, GameObject character)
    {
        var serialized = new SerializedObject(player);
        var controller = (RuntimeAnimatorController)serialized.FindProperty("_animatorController").objectReferenceValue;
        if (controller == null)
        {
            Debug.LogWarning("Assign an Animator Controller, then pick the character again.", player);
            return;
        }

        string fbxPath = AssetDatabase.GetAssetPath(PrefabUtility.GetCorrespondingObjectFromOriginalSource(character));
        if (string.IsNullOrEmpty(fbxPath))
            fbxPath = AssetDatabase.GetAssetPath(character);

        var needed = new HashSet<string>(controller.animationClips.Select(c => c.name));
        AnimationClip[] clips = AssetDatabase.LoadAllAssetsAtPath(fbxPath).OfType<AnimationClip>()
            .Where(c => needed.Remove(c.name)).OrderBy(c => c.name).ToArray();
        if (needed.Count > 0)
            Debug.LogWarning($"{character.name} has no {string.Join(", ", needed)} animation, so the default is used.", character);

        SerializedProperty property = serialized.FindProperty("_characterClips");
        property.arraySize = clips.Length;
        for (int i = 0; i < clips.Length; i++)
            property.GetArrayElementAtIndex(i).objectReferenceValue = clips[i];
        serialized.ApplyModifiedProperties();
    }
}
