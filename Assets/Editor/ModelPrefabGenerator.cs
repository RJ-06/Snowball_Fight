using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Creates a prefab variant for every FBX in Assets/3DModels, with a suitable collider.
/// Existing prefabs are never overwritten: delete one and run again to regenerate it.
/// </summary>
public static class ModelPrefabGenerator
{
    const string ModelRoot = "Assets/3DModels";
    const string PrefabRoot = "Assets/Prefabs";

    // Snow and grass stick out this far past the grid on each side of a block.
    const float BlockLip = 0.041f;

    enum ColliderKind { None, GridBox, Box, Convex, Mesh }

    // First match wins. Paths look like "environment/block-snow-large".
    static readonly (string pattern, ColliderKind kind)[] Rules =
    {
        // Gameplay objects that need their own setup, and decoration you walk through.
        (@"/(character|aid|weapon|shield)[-_]", ColliderKind.None),
        (@"/(coin-.*|heart|jewel|key|star|arrows?)$", ColliderKind.None),
        (@"/(flowers.*|grass|plant|mushrooms)$|^environment/stones$", ColliderKind.None),

        // Terrain blocks.
        (@"/block-(snow|grass).*curve", ColliderKind.Mesh),
        (@"/block-(snow|grass).*(slope|corner|edge|hexagon)", ColliderKind.Convex),
        (@"/block-(snow|grass)", ColliderKind.GridBox),

        // Solid objects that may be given a Rigidbody, which rules out non-convex meshes.
        (@"/(block-moving.*|crate.*|brick)$|^environment/platform(-fortified)?$", ColliderKind.Box),
        (@"/(barrel|bomb|chest|lock|saw|spike-block.*|item-luggage.*|wheelchair.*)$", ColliderKind.Convex),

        // Everything else is scenery: exact shape, static only.
        (@".", ColliderKind.Mesh),
    };

    [MenuItem("Tools/Generate Model Prefabs")]
    public static void Generate()
    {
        int created = 0, skipped = 0;
        var models = AssetDatabase.FindAssets("t:Model", new[] { ModelRoot })
            .Select(AssetDatabase.GUIDToAssetPath)
            .Where(p => p.EndsWith(".fbx", System.StringComparison.OrdinalIgnoreCase))
            .Distinct().OrderBy(p => p).ToArray();

        try
        {
            for (int i = 0; i < models.Length; i++)
            {
                EditorUtility.DisplayProgressBar("Generating prefabs", models[i], (float)i / models.Length);
                if (CreatePrefab(models[i])) created++; else skipped++;
            }
        }
        finally
        {
            EditorUtility.ClearProgressBar();
            AssetDatabase.SaveAssets();
        }
        Debug.Log($"Model prefabs: {created} created, {skipped} already existed.");
    }

    static bool CreatePrefab(string modelPath)
    {
        string pack = modelPath.Substring(ModelRoot.Length + 1).Split('/')[0];
        string name = Path.GetFileNameWithoutExtension(modelPath);
        string folder = $"{PrefabRoot}/{pack}/{Category(name)}";
        string prefabPath = $"{folder}/{name}.prefab";
        if (File.Exists(prefabPath)) return false;

        EnsureFolder(folder);
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(model);
        try
        {
            instance.transform.SetPositionAndRotation(Vector3.zero, model.transform.rotation);
            AddColliders(instance, Rules.First(r => Regex.IsMatch($"{pack}/{name}", r.pattern)).kind);
            PrefabUtility.SaveAsPrefabAsset(instance, prefabPath);
        }
        finally
        {
            Object.DestroyImmediate(instance);
        }
        return true;
    }

    static string Category(string name)
    {
        if (name.StartsWith("block-snow")) return "Snow Blocks";
        if (name.StartsWith("block-grass")) return "Grass Blocks";
        if (name.StartsWith("character-")) return "Characters";
        return "Props";
    }

    static void AddColliders(GameObject root, ColliderKind kind)
    {
        if (kind == ColliderKind.None) return;

        if (kind == ColliderKind.Mesh || kind == ColliderKind.Convex)
        {
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>())
            {
                var mesh = filter.gameObject.AddComponent<MeshCollider>();
                mesh.sharedMesh = filter.sharedMesh;
                mesh.convex = kind == ColliderKind.Convex;
            }
            return;
        }

        Bounds bounds = LocalBounds(root);
        if (kind == ColliderKind.GridBox)
        {
            // Trim the lip so neighbouring colliders meet exactly on the grid.
            Vector3 size = bounds.size - new Vector3(BlockLip * 2, 0, BlockLip * 2);
            bounds.size = new Vector3(Round(size.x), Round(size.y), Round(size.z));
            bounds.center = new Vector3(Round(bounds.center.x), Round(bounds.center.y), Round(bounds.center.z));
        }
        var box = root.AddComponent<BoxCollider>();
        box.center = bounds.center;
        box.size = bounds.size;
    }

    static float Round(float value) => Mathf.Round(value * 20f) / 20f;

    static Bounds LocalBounds(GameObject root)
    {
        var points = root.GetComponentsInChildren<MeshFilter>().SelectMany(f =>
        {
            Matrix4x4 toRoot = root.transform.worldToLocalMatrix * f.transform.localToWorldMatrix;
            Bounds b = f.sharedMesh.bounds;
            return Enumerable.Range(0, 8).Select(i => toRoot.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents,
                new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1))));
        }).ToArray();
        var bounds = new Bounds(points[0], Vector3.zero);
        foreach (var p in points) bounds.Encapsulate(p);
        return bounds;
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }
}
