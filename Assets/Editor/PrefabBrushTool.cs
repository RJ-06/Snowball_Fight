using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Random = UnityEngine.Random;

/// <summary>
/// Paint a random mix of prefabs (trees, rocks, flowers) onto the ground in the Scene view, or erase them.
/// Open with Tools > Prefab Brush.
/// </summary>
public class PrefabBrushTool : EditorWindow
{
    internal const string ParentName = "Scatter";
    const string PaletteKey = "PrefabBrush.Palette";
    const int MaxPerStamp = 200;
    const int MaxAttempts = 1000;

    // Random placement stops finding room at about this many objects per spacing x spacing of area.
    const float FullDensity = 0.7f;

    // Objects that aren't in the palette only need to be this far away, so flowers can sit near trees.
    const float OtherSpacing = 0.3f;

    // How far above the brush (on top of its radius) to start looking for ground.
    const float CastMargin = 3f;

    // How much the ground may differ from a flat surface within the edge margin.
    const float EdgeTolerance = 0.2f;

    static readonly Regex GroundName = new("^block-(snow|grass)");

    enum Mode { Paint, Erase }
    enum Turn { None, QuarterTurns, Any }

    [Serializable]
    class Entry
    {
        public GameObject prefab;
        public float weight = 1;
    }

    class Placed
    {
        public GameObject go;
        public Vector3 position;
        public bool inPalette, painted;
    }

    [SerializeField] Mode mode;
    [SerializeField] List<Entry> palette = new();
    [SerializeField] float radius = 3;
    [SerializeField] float spacing = 1.5f;
    [SerializeField] float density = 0.5f;
    [SerializeField] Turn turn = Turn.Any;
    [SerializeField] float minScale = 0.85f, maxScale = 1.2f;
    [SerializeField] float tilt;
    [SerializeField] bool alignToSlope;
    [SerializeField] float sink;
    [SerializeField] bool onlyOnBlocks = true;
    [SerializeField] float maxSlope = 30;
    [SerializeField] float edgeMargin = 0.25f;
    [SerializeField] bool eraseOnlyPalette;
    [SerializeField] Vector2 scroll;

    bool active;
    bool painting;
    bool strokeErases;
    int undoGroup;
    int strokeCount;
    Vector3 lastStamp;
    readonly List<Placed> placed = new();

    bool Ready => palette.Any(e => e.prefab != null && e.weight > 0) || (mode == Mode.Erase && !eraseOnlyPalette);

    [MenuItem("Tools/Prefab Brush")]
    static void Open() => GetWindow<PrefabBrushTool>("Prefab Brush");

    void OnEnable()
    {
        SceneView.duringSceneGui += OnSceneGUI;
        if (palette.Count == 0) LoadPalette();
    }

    void OnDisable()
    {
        SceneView.duringSceneGui -= OnSceneGUI;
        SetActive(false);
    }

    internal void Stop() => SetActive(false);

    void SetActive(bool value)
    {
        if (active == value) return;
        EndStroke();
        if (value)
            foreach (var other in Resources.FindObjectsOfTypeAll<BlockFillTool>()) other.Stop();
        active = value;
        Tools.hidden = active;
        SceneView.RepaintAll();
        Repaint();
    }

    // ---- Window ----

    void OnGUI()
    {
        scroll = EditorGUILayout.BeginScrollView(scroll);
        mode = (Mode)GUILayout.Toolbar((int)mode, new[] { "Paint", "Erase" });
        EditorGUILayout.Space();

        DrawPalette();
        EditorGUILayout.Space();

        radius = EditorGUILayout.Slider(new GUIContent("Brush radius", "[ and ] change this in the Scene view."), radius, 0.25f, 20);
        if (mode == Mode.Paint)
        {
            spacing = EditorGUILayout.Slider(new GUIContent("Spacing", "Smallest distance between objects from this list."), spacing, 0.1f, 10);
            density = EditorGUILayout.Slider(new GUIContent("Density", "How full the brush gets. 1 packs in as many as the spacing allows."), density, 0.05f, 1);

            EditorGUILayout.Space();
            turn = (Turn)EditorGUILayout.EnumPopup(new GUIContent("Random rotation", "Quarter turns suit crates and fences."), turn);
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel("Random scale");
                minScale = Mathf.Max(0.05f, EditorGUILayout.FloatField(minScale));
                maxScale = Mathf.Max(0.05f, EditorGUILayout.FloatField(maxScale));
            }
            tilt = EditorGUILayout.Slider(new GUIContent("Random tilt", "Degrees each object may lean."), tilt, 0, 30);
            sink = EditorGUILayout.FloatField(new GUIContent("Sink", "How far to push objects into the ground."), sink);
            alignToSlope = EditorGUILayout.Toggle(new GUIContent("Align to slope", "Lean with the ground instead of standing upright."), alignToSlope);

            EditorGUILayout.Space();
            maxSlope = EditorGUILayout.Slider(new GUIContent("Max slope", "Leave steeper ground empty."), maxSlope, 0, 90);
            edgeMargin = EditorGUILayout.Slider(new GUIContent("Edge margin", "Distance to keep from drops and walls."), edgeMargin, 0, 2);
        }
        else
        {
            eraseOnlyPalette = EditorGUILayout.Toggle(new GUIContent("Only these prefabs", "Erase only the prefabs listed above."), eraseOnlyPalette);
            EditorGUILayout.HelpBox($"Erases objects under \"{ParentName}\", so things you placed by hand are safe.", MessageType.None);
        }
        onlyOnBlocks = EditorGUILayout.Toggle(new GUIContent("Only on blocks", "Use only snow and grass blocks as ground. Turn off to use anything with a collider."), onlyOnBlocks);

        EditorGUILayout.Space();
        string label = active
            ? $"{(mode == Mode.Paint ? "Painting" : "Erasing")}: drag in the Scene view (Esc to stop)"
            : mode == Mode.Paint ? "Start painting" : "Start erasing";
        using (new EditorGUI.DisabledScope(!Ready))
        {
            bool now = GUILayout.Toggle(active && Ready, label, "Button", GUILayout.Height(30));
            SetActive(now);
        }
        if (mode == Mode.Paint) EditorGUILayout.LabelField("Hold Shift to erase.", EditorStyles.centeredGreyMiniLabel);
        EditorGUILayout.EndScrollView();
        if (GUI.changed) SceneView.RepaintAll();
    }

    void DrawPalette()
    {
        EditorGUILayout.LabelField(new GUIContent("Prefabs", "The slider sets how often each one is picked."), EditorStyles.boldLabel);

        EditorGUI.BeginChangeCheck();
        int remove = -1;
        for (int i = 0; i < palette.Count; i++)
            using (new EditorGUILayout.HorizontalScope())
            {
                var picked = (GameObject)EditorGUILayout.ObjectField(palette[i].prefab, typeof(GameObject), false);
                if (picked == null || IsUsable(picked)) palette[i].prefab = picked;
                palette[i].weight = EditorGUILayout.Slider(palette[i].weight, 0, 1);
                if (GUILayout.Button("X", GUILayout.Width(22))) remove = i;
            }
        if (remove >= 0) palette.RemoveAt(remove);
        if (EditorGUI.EndChangeCheck()) SavePalette();

        Rect drop = GUILayoutUtility.GetRect(0, 32, GUILayout.ExpandWidth(true));
        GUI.Box(drop, "Drag prefabs here", EditorStyles.helpBox);
        HandleDrop(drop);

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Add selected")) AddPrefabs(Selection.gameObjects);
            if (GUILayout.Button("Clear"))
            {
                palette.Clear();
                SavePalette();
            }
        }
    }

    void HandleDrop(Rect area)
    {
        Event e = Event.current;
        if (e.type is not (EventType.DragUpdated or EventType.DragPerform) || !area.Contains(e.mousePosition)) return;

        var prefabs = DragAndDrop.objectReferences.OfType<GameObject>().Where(IsUsable).ToList();
        DragAndDrop.visualMode = prefabs.Count > 0 ? DragAndDropVisualMode.Copy : DragAndDropVisualMode.Rejected;
        if (e.type == EventType.DragPerform && prefabs.Count > 0)
        {
            DragAndDrop.AcceptDrag();
            AddPrefabs(prefabs);
        }
        e.Use();
    }

    internal void AddPrefabs(IEnumerable<GameObject> prefabs)
    {
        foreach (var prefab in prefabs)
            if (IsUsable(prefab) && palette.All(e => e.prefab != prefab))
                palette.Add(new Entry { prefab = prefab });
        SavePalette();
        Repaint();
    }

    static bool IsUsable(GameObject go) =>
        PrefabUtility.GetPrefabAssetType(go) is PrefabAssetType.Regular or PrefabAssetType.Variant
        && EditorUtility.IsPersistent(go) && go.transform.parent == null;

    // The list is remembered for this project after the window is closed.
    void SavePalette() =>
        EditorUserSettings.SetConfigValue(PaletteKey, string.Join(";", palette.Where(e => e.prefab != null).Select(e =>
            AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(e.prefab)) + ":" + e.weight.ToString(CultureInfo.InvariantCulture))));

    void LoadPalette()
    {
        foreach (string item in (EditorUserSettings.GetConfigValue(PaletteKey) ?? "").Split(';'))
        {
            string[] parts = item.Split(':');
            if (parts.Length != 2 || !float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float weight)) continue;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(parts[0]));
            if (prefab != null) palette.Add(new Entry { prefab = prefab, weight = weight });
        }
    }

    // ---- Scene view ----

    void OnSceneGUI(SceneView view)
    {
        if (!active || !Ready) return;

        Event e = Event.current;
        int control = GUIUtility.GetControlID("PrefabBrush".GetHashCode(), FocusType.Passive);

        switch (e.GetTypeForControl(control))
        {
            case EventType.Layout:
                HandleUtility.AddDefaultControl(control);
                break;

            case EventType.MouseMove:
                view.Repaint();
                break;

            case EventType.MouseDown when e.button == 0 && !e.alt:
                GUIUtility.hotControl = control;
                BeginStroke(mode == Mode.Erase || e.shift);
                if (TryGetGround(HandleUtility.GUIPointToWorldRay(e.mousePosition), out RaycastHit first)) Stamp(first.point);
                e.Use();
                break;

            case EventType.MouseDrag when painting && e.button == 0:
                if (TryGetGround(HandleUtility.GUIPointToWorldRay(e.mousePosition), out RaycastHit next)
                    && Vector3.Distance(next.point, lastStamp) >= radius * 0.4f)
                    Stamp(next.point);
                view.Repaint();
                e.Use();
                break;

            case EventType.MouseUp when painting && e.button == 0:
                GUIUtility.hotControl = 0;
                if (strokeCount == 0 && !strokeErases)
                    view.ShowNotification(new GUIContent("No room here"), 1);
                EndStroke();
                e.Use();
                break;

            case EventType.KeyDown when e.keyCode is KeyCode.LeftBracket or KeyCode.RightBracket:
                radius = Mathf.Clamp(radius * (e.keyCode == KeyCode.LeftBracket ? 0.8f : 1.25f), 0.25f, 20);
                Repaint();
                view.Repaint();
                e.Use();
                break;

            case EventType.KeyDown when e.keyCode == KeyCode.Escape:
                if (painting) GUIUtility.hotControl = 0;
                SetActive(false);
                e.Use();
                break;

            case EventType.Repaint:
                DrawBrush(e);
                break;
        }
    }

    void DrawBrush(Event e)
    {
        if (!TryGetGround(HandleUtility.GUIPointToWorldRay(e.mousePosition), out RaycastHit hit)) return;
        bool erases = painting ? strokeErases : mode == Mode.Erase || e.shift;
        Color color = erases ? Color.red : Color.cyan;
        Handles.color = new Color(color.r, color.g, color.b, 0.1f);
        Handles.DrawSolidDisc(hit.point, Vector3.up, radius);
        Handles.color = color;
        Handles.DrawWireDisc(hit.point, Vector3.up, radius, 2);
    }

    // ---- Strokes ----

    /// <summary>Everything until EndStroke becomes a single undo step.</summary>
    internal void BeginStroke(bool erase)
    {
        EndStroke();
        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName(erase ? "Erase scatter" : "Paint prefabs");
        undoGroup = Undo.GetCurrentGroup();
        painting = true;
        strokeErases = erase;
        strokeCount = 0;
        FindPlaced();
    }

    internal void Stamp(Vector3 center)
    {
        lastStamp = center;
        strokeCount += strokeErases ? EraseStamp(center) : PaintStamp(center);
    }

    internal void EndStroke()
    {
        if (!painting) return;
        painting = false;
        if (strokeErases && strokeCount > 0)
        {
            Transform parent = FindParent();
            if (parent != null && parent.childCount == 0 && parent.GetComponents<Component>().Length == 1)
                Undo.DestroyObjectImmediate(parent.gameObject);
        }
        placed.Clear();
        Undo.CollapseUndoOperations(undoGroup);
        Undo.IncrementCurrentGroup();
    }

    int PaintStamp(Vector3 center)
    {
        // Colliders placed by the last stamp aren't in the physics scene until it is synced.
        Physics.SyncTransforms();
        PhysicsScene physics = GetPhysics();

        float area = Mathf.PI * radius * radius;
        int target = Mathf.Clamp(Mathf.RoundToInt(density * FullDensity * area / (spacing * spacing)), 1, MaxPerStamp);
        int missing = target - placed.Count(p => p.inPalette && InBrush(p.position, center));

        int count = 0;
        for (int attempt = 0; attempt < MaxAttempts && count < missing; attempt++)
        {
            Vector2 offset = Random.insideUnitCircle * radius;
            if (!TryGetSpot(physics, center, offset, out RaycastHit hit)) continue;
            if (placed.Any(p => Vector3.Distance(p.position, hit.point) < (p.inPalette ? spacing : OtherSpacing))) continue;
            Place(PickPrefab(), hit);
            count++;
        }
        return count;
    }

    void Place(GameObject prefab, RaycastHit hit)
    {
        float yaw = turn switch
        {
            Turn.Any => Random.Range(0f, 360f),
            Turn.QuarterTurns => Random.Range(0, 4) * 90,
            _ => 0
        };
        Quaternion lean = Quaternion.Euler(Random.Range(-tilt, tilt), 0, Random.Range(-tilt, tilt));
        Quaternion slope = alignToSlope ? Quaternion.FromToRotation(Vector3.up, hit.normal) : Quaternion.identity;

        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, FindParent() ?? CreateParent());
        go.transform.SetPositionAndRotation(hit.point + Vector3.down * sink,
            slope * lean * Quaternion.Euler(0, yaw, 0) * prefab.transform.rotation);
        go.transform.localScale = prefab.transform.localScale * Random.Range(Mathf.Min(minScale, maxScale), Mathf.Max(minScale, maxScale));
        Undo.RegisterCreatedObjectUndo(go, "Paint prefabs");
        placed.Add(new Placed { go = go, position = hit.point, inPalette = true, painted = true });
    }

    int EraseStamp(Vector3 center)
    {
        var visibility = SceneVisibilityManager.instance;
        var targets = placed.Where(p => p.painted && (p.inPalette || !eraseOnlyPalette) && InBrush(p.position, center)
            && !visibility.IsHidden(p.go) && !visibility.IsPickingDisabled(p.go)).ToList();
        foreach (var target in targets)
        {
            placed.Remove(target);
            Undo.DestroyObjectImmediate(target.go);
        }
        return targets.Count;
    }

    bool InBrush(Vector3 position, Vector3 center) =>
        new Vector2(position.x - center.x, position.z - center.z).sqrMagnitude <= radius * radius
        && Mathf.Abs(position.y - center.y) <= radius + CastMargin;

    GameObject PickPrefab()
    {
        var usable = palette.Where(e => e.prefab != null && e.weight > 0).ToList();
        float pick = Random.Range(0, usable.Sum(e => e.weight));
        foreach (var entry in usable)
        {
            pick -= entry.weight;
            if (pick <= 0) return entry.prefab;
        }
        return usable[^1].prefab;
    }

    /// <summary>Finds copies of the palette's prefabs wherever they are, and everything this tool has painted.</summary>
    void FindPlaced()
    {
        placed.Clear();
        var paths = palette.Where(e => e.prefab != null).Select(e => AssetDatabase.GetAssetPath(e.prefab)).ToHashSet();
        var seen = new HashSet<GameObject>();
        foreach (var renderer in StageUtility.GetCurrentStageHandle().FindComponentsOfType<Renderer>())
        {
            GameObject root = PrefabUtility.GetNearestPrefabInstanceRoot(renderer.gameObject);
            if (root == null || !seen.Add(root)) continue;
            bool painted = root.transform.parent != null && root.transform.parent.name == ParentName;
            bool inPalette = paths.Contains(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(root));
            if (painted || inPalette)
                placed.Add(new Placed { go = root, position = root.transform.position, inPalette = inPalette, painted = painted });
        }
    }

    static Transform FindParent()
    {
        // At the top of the scene, or directly under the root of the prefab being edited.
        var stage = PrefabStageUtility.GetCurrentPrefabStage();
        if (stage != null) return stage.prefabContentsRoot.transform.Find(ParentName);
        var root = SceneManager.GetActiveScene().GetRootGameObjects().FirstOrDefault(go => go.name == ParentName);
        return root != null ? root.transform : null;
    }

    static Transform CreateParent()
    {
        var parent = new GameObject(ParentName);
        StageUtility.PlaceGameObjectInCurrentStage(parent);
        Undo.RegisterCreatedObjectUndo(parent, "Paint prefabs");
        return parent.transform;
    }

    // ---- Ground ----

    static PhysicsScene GetPhysics()
    {
        var stage = PrefabStageUtility.GetCurrentPrefabStage();
        return stage != null ? stage.scene.GetPhysicsScene() : Physics.defaultPhysicsScene;
    }

    /// <summary>The nearest ground along the ray, looking through trees and other objects.</summary>
    bool TryGetGround(Ray ray, out RaycastHit ground)
    {
        PhysicsScene physics = GetPhysics();
        ground = default;
        Vector3 origin = ray.origin;
        for (int i = 0; i < 50; i++)
        {
            if (!physics.Raycast(origin, ray.direction, out ground, 2000, Physics.AllLayers, QueryTriggerInteraction.Ignore)) return false;
            if (IsGround(ground.collider)) return true;
            origin = ground.point + ray.direction * 0.01f;
        }
        return false;
    }

    /// <summary>Ground below a point in the brush, if it is uncovered, not too steep and not next to a drop or wall.</summary>
    bool TryGetSpot(PhysicsScene physics, Vector3 center, Vector2 offset, out RaycastHit hit)
    {
        if (!CastDown(physics, center, offset, out hit) || !IsGround(hit.collider)) return false;
        if (Vector3.Angle(hit.normal, Vector3.up) > maxSlope) return false;
        if (edgeMargin <= 0 || hit.normal.y < 0.01f) return true;

        for (int i = 0; i < 4; i++)
        {
            Vector2 side = (i < 2 ? Vector2.right : Vector2.up) * (i % 2 == 0 ? edgeMargin : -edgeMargin);
            if (!CastDown(physics, center, offset + side, out RaycastHit near)) return false;
            float expected = hit.point.y - (hit.normal.x * side.x + hit.normal.z * side.y) / hit.normal.y;
            if (Mathf.Abs(near.point.y - expected) > EdgeTolerance) return false;
        }
        return true;
    }

    bool CastDown(PhysicsScene physics, Vector3 center, Vector2 offset, out RaycastHit hit)
    {
        float reach = radius + CastMargin;
        Vector3 start = center + new Vector3(offset.x, reach, offset.y);
        hit = default;
        // A ray can't see a collider it starts inside, such as a tall cliff.
        if (physics.OverlapSphere(start, 0.01f, overlaps, Physics.AllLayers, QueryTriggerInteraction.Ignore) > 0) return false;
        return physics.Raycast(start, Vector3.down, out hit, reach * 2, Physics.AllLayers, QueryTriggerInteraction.Ignore);
    }

    static readonly Collider[] overlaps = new Collider[1];

    bool IsGround(Collider collider)
    {
        if (!onlyOnBlocks) return !IsPainted(collider.transform);
        // A merged fill's collider is on its parent, which is named after the block.
        if (GroundName.IsMatch(collider.name)) return true;
        // Still recognise a block that has been renamed.
        var original = PrefabUtility.GetCorrespondingObjectFromOriginalSource(collider.gameObject);
        return original != null && GroundName.IsMatch(original.transform.root.name);
    }

    static bool IsPainted(Transform t)
    {
        for (; t != null; t = t.parent)
            if (t.name == ParentName) return true;
        return false;
    }
}
