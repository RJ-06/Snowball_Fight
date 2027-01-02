using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Drag a rectangle in the Scene view to fill it with a prefab, or to erase the blocks in it.
/// Open with Tools > Block Fill.
/// </summary>
public class BlockFillTool : EditorWindow
{
    const float GridSize = 0.5f;
    const int MaxBlocks = 20000;
    const string ParentSuffix = " fill";

    // How far a model may stick out past its grid cell in total (snow lip, rounding).
    const float SizeTolerance = 0.15f;

    enum Mode { Fill, Erase }

    [SerializeField] Mode mode;
    [SerializeField] bool eraseAllHeights;
    [SerializeField] bool eraseOnlyPrefab;
    [SerializeField] GameObject prefab;
    [SerializeField] Vector2 spacing = Vector2.one;
    [SerializeField] float height;
    [SerializeField] int quarterTurns;
    [SerializeField] bool skipOccupied = true;
    [SerializeField] bool mergeColliders;

    bool active;
    bool dragging;
    Vector3 dragStart, dragEnd;
    List<GameObject> eraseTargets = new();

    bool Ready => prefab != null || (mode == Mode.Erase && !eraseOnlyPrefab);

    [MenuItem("Tools/Block Fill")]
    static void Open() => GetWindow<BlockFillTool>("Block Fill");

    void OnEnable() => SceneView.duringSceneGui += OnSceneGUI;

    void OnDisable()
    {
        SceneView.duringSceneGui -= OnSceneGUI;
        SetActive(false);
    }

    // Clicking a prefab in the Project window picks it.
    void OnSelectionChange()
    {
        var selected = Selection.activeObject as GameObject;
        if (selected != null && IsUsable(selected)) SetPrefab(selected);
    }

    static bool IsUsable(GameObject go) =>
        PrefabUtility.GetPrefabAssetType(go) is PrefabAssetType.Regular or PrefabAssetType.Variant
        && EditorUtility.IsPersistent(go) && go.transform.parent == null;

    void SetPrefab(GameObject value)
    {
        prefab = value;
        if (prefab != null) spacing = GetCell(prefab).size;
        Repaint();
    }

    internal void Stop() => SetActive(false);

    void SetActive(bool value)
    {
        if (active == value) return;
        if (value)
            foreach (var other in Resources.FindObjectsOfTypeAll<PrefabBrushTool>()) other.Stop();
        active = value;
        dragging = false;
        Tools.hidden = active;
        SceneView.RepaintAll();
        Repaint();
    }

    void OnGUI()
    {
        mode = (Mode)GUILayout.Toolbar((int)mode, new[] { "Fill", "Erase (empty)" });
        EditorGUILayout.Space();

        EditorGUI.BeginChangeCheck();
        var picked = (GameObject)EditorGUILayout.ObjectField("Prefab", prefab, typeof(GameObject), false);
        if (EditorGUI.EndChangeCheck() && (picked == null || IsUsable(picked))) SetPrefab(picked);

        if (mode == Mode.Fill)
        {
            var newSpacing = EditorGUILayout.Vector2Field(new GUIContent("Spacing (X, Z)", "Set from the prefab's size. Change it to spread blocks out."), spacing);
            spacing = Vector2.Max(newSpacing, Vector2.one * 0.1f);
        }

        height = EditorGUILayout.FloatField(new GUIContent("Height (Y)", "The height blocks are placed at, or erased from."), height);
        using (new EditorGUILayout.HorizontalScope())
        {
            EditorGUILayout.PrefixLabel(" ");
            if (GUILayout.Button("Lower 0.5")) height -= GridSize;
            if (GUILayout.Button("Raise 0.5")) height += GridSize;
        }
        if (mode == Mode.Fill)
        {
            quarterTurns = EditorGUILayout.IntPopup("Rotation", quarterTurns, new[] { "0°", "90°", "180°", "270°" }, new[] { 0, 1, 2, 3 });
            skipOccupied = EditorGUILayout.Toggle(new GUIContent("Skip occupied", "Leave out blocks that would overlap something already there."), skipOccupied);
            mergeColliders = EditorGUILayout.Toggle(new GUIContent("Merge colliders", "Give each new fill one box collider instead of one per block. Erasing part of it with this tool brings the blocks' own colliders back."), mergeColliders);
            if (mergeColliders && prefab != null && !TryGetMergeBox(prefab, quarterTurns, spacing, out _, out _))
                EditorGUILayout.HelpBox("This prefab keeps its own colliders: merging needs box-shaped blocks with no gaps between them.", MessageType.Info);
        }
        else
        {
            eraseAllHeights = EditorGUILayout.Toggle(new GUIContent("All heights", "Erase every layer in the rectangle, not just the one at Height."), eraseAllHeights);
            eraseOnlyPrefab = EditorGUILayout.Toggle(new GUIContent("Only this prefab", "Erase only copies of the prefab chosen above."), eraseOnlyPrefab);
        }

        EditorGUILayout.Space();
        string label = active
            ? $"{(mode == Mode.Fill ? "Filling" : "Erasing")}: drag in the Scene view (Esc to stop)"
            : mode == Mode.Fill ? "Start filling" : "Start erasing";
        using (new EditorGUI.DisabledScope(!Ready))
        {
            bool now = GUILayout.Toggle(active && Ready, label, "Button", GUILayout.Height(30));
            SetActive(now);
        }
        if (GUI.changed) SceneView.RepaintAll();
    }

    void OnSceneGUI(SceneView view)
    {
        if (!active || !Ready) return;

        Event e = Event.current;
        int control = GUIUtility.GetControlID("BlockFill".GetHashCode(), FocusType.Passive);

        switch (e.GetTypeForControl(control))
        {
            case EventType.Layout:
                HandleUtility.AddDefaultControl(control);
                break;

            case EventType.MouseDown when e.button == 0 && !e.alt:
                if (TryGetPoint(e.mousePosition, out dragStart))
                {
                    dragStart = Snap(dragStart);
                    dragEnd = dragStart;
                    dragging = true;
                    eraseTargets.Clear();
                    GUIUtility.hotControl = control;
                    e.Use();
                }
                break;

            case EventType.MouseDrag when dragging:
                if (TryGetPoint(e.mousePosition, out Vector3 point)) dragEnd = point;
                if (mode == Mode.Erase)
                    eraseTargets = FindBlocks(dragStart, Snap(dragEnd), eraseAllHeights, eraseOnlyPrefab ? prefab : null);
                view.Repaint();
                e.Use();
                break;

            case EventType.MouseUp when dragging && e.button == 0:
                dragging = false;
                GUIUtility.hotControl = 0;
                e.Use();
                if (mode == Mode.Erase) Erase(eraseTargets);
                else FillDraggedArea(view);
                break;

            case EventType.KeyDown when e.keyCode == KeyCode.Escape:
                if (dragging)
                {
                    dragging = false;
                    GUIUtility.hotControl = 0;
                    view.Repaint();
                }
                else SetActive(false);
                e.Use();
                break;

            case EventType.Repaint when dragging:
                if (mode == Mode.Erase) DrawErasePreview();
                else DrawPreview();
                break;
        }
    }

    void FillDraggedArea(SceneView view)
    {
        var positions = GetPositions(prefab, dragStart, dragEnd, spacing, quarterTurns, out _, out _);
        if (positions.Count > MaxBlocks)
            view.ShowNotification(new GUIContent($"Too many blocks (limit {MaxBlocks})"));
        else if (positions.Count > 0)
        {
            BoxCollider source = null;
            Bounds box = default;
            bool merge = mergeColliders && TryGetMergeBox(prefab, quarterTurns, spacing, out source, out box);
            int placed = Fill(prefab, positions, quarterTurns, skipOccupied, merge ? source : null, box);
            if (placed < positions.Count)
                view.ShowNotification(new GUIContent($"Placed {placed}, skipped {positions.Count - placed} occupied"
                    + (merge && placed > 0 ? "\nColliders not merged: the fill has gaps" : "")));
        }
    }

    bool TryGetPoint(Vector2 mouse, out Vector3 point)
    {
        Ray ray = HandleUtility.GUIPointToWorldRay(mouse);
        bool hit = new Plane(Vector3.up, new Vector3(0, height, 0)).Raycast(ray, out float distance);
        point = ray.GetPoint(distance);
        return hit;
    }

    static Vector3 Snap(Vector3 p) =>
        new(Mathf.Round(p.x / GridSize) * GridSize, p.y, Mathf.Round(p.z / GridSize) * GridSize);

    void DrawPreview()
    {
        var positions = GetPositions(prefab, dragStart, dragEnd, spacing, quarterTurns, out Vector2 step, out Vector2Int count);
        if (positions.Count == 0) return;

        Handles.color = positions.Count > MaxBlocks ? Color.red : Color.cyan;
        Vector3 x = Vector3.right * step.x, z = Vector3.forward * step.y;
        if (positions.Count <= MaxBlocks)
        {
            for (int i = 0; i <= count.x; i++) Handles.DrawLine(dragStart + x * i, dragStart + x * i + z * count.y);
            for (int i = 0; i <= count.y; i++) Handles.DrawLine(dragStart + z * i, dragStart + z * i + x * count.x);
        }
        else Handles.DrawWireCube(dragStart + (x * count.x + z * count.y) / 2, x * count.x + z * count.y);
        Handles.Label(dragStart + x * count.x + z * count.y, $"{count.x} x {count.y} = {positions.Count}", EditorStyles.whiteLargeLabel);
    }

    void DrawErasePreview()
    {
        Vector3 size = Snap(dragEnd) - dragStart;
        Handles.color = Color.red;
        Handles.DrawWireCube(dragStart + size / 2, size);
        foreach (var target in eraseTargets)
        {
            Bounds b = GetWorldBounds(target);
            Handles.DrawWireCube(b.center, b.size);
        }
        Handles.Label(dragStart + size, $"Erase {eraseTargets.Count}", EditorStyles.whiteLargeLabel);
    }

    /// <summary>
    /// Placed model prefabs whose centre is inside the rectangle. Leaves out anything that isn't a
    /// direct copy of a model (such as a fort saved as its own prefab), and hidden or unpickable objects.
    /// </summary>
    internal static List<GameObject> FindBlocks(Vector3 a, Vector3 b, bool allHeights, GameObject only)
    {
        Vector3 min = Vector3.Min(a, b), max = Vector3.Max(a, b);
        var visibility = SceneVisibilityManager.instance;
        return StageUtility.GetCurrentStageHandle().FindComponentsOfType<Renderer>()
            .Select(r => PrefabUtility.GetOutermostPrefabInstanceRoot(r.gameObject))
            .Where(go => go != null).Distinct()
            .Where(go =>
            {
                float y = go.transform.position.y;
                if (!allHeights && (y < a.y - 0.05f || y >= a.y + GridSize - 0.05f)) return false;
                Vector3 center = GetWorldBounds(go).center;
                if (center.x <= min.x || center.x >= max.x || center.z <= min.z || center.z >= max.z) return false;
                if (visibility.IsHidden(go) || visibility.IsPickingDisabled(go)) return false;
                if (only != null) return PrefabUtility.GetCorrespondingObjectFromSource(go) == only;
                var original = PrefabUtility.GetCorrespondingObjectFromOriginalSource(go);
                return PrefabUtility.GetPrefabAssetType(original) == PrefabAssetType.Model;
            }).ToList();
    }

    /// <summary>Deletes the blocks as a single undo step, along with any fill parents left empty.</summary>
    internal static void Erase(List<GameObject> blocks)
    {
        if (blocks.Count == 0) return;
        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName($"Erase {blocks.Count} blocks");
        var parents = blocks.Select(b => b.transform.parent).Where(p => p != null).Distinct().ToList();
        foreach (var block in blocks) Undo.DestroyObjectImmediate(block);
        foreach (var parent in parents) SplitCollider(parent);
        foreach (var parent in parents)
            if (parent.childCount == 0 && parent.name.EndsWith(ParentSuffix) && parent.GetComponents<Component>().Length == 1)
                Undo.DestroyObjectImmediate(parent.gameObject);
        Undo.IncrementCurrentGroup();
        blocks.Clear();
    }

    /// <summary>Swaps a merged fill's single collider back to one per block, so erased blocks leave real holes.</summary>
    static void SplitCollider(Transform parent)
    {
        if (!parent.name.EndsWith(ParentSuffix) || !parent.TryGetComponent(out BoxCollider merged)) return;
        foreach (Transform block in parent)
            foreach (var collider in block.GetComponentsInChildren<BoxCollider>(true))
            {
                Undo.RecordObject(collider, "Split colliders");
                collider.enabled = true;
                PrefabUtility.RecordPrefabInstancePropertyModifications(collider);
            }
        Undo.DestroyObjectImmediate(merged);
    }

    /// <summary>
    /// The prefab's collider and its bounds around the pivot, if copies at this spacing form one solid box:
    /// it must have a single, solid, grid-aligned box collider that leaves no gap to the next block.
    /// </summary>
    static bool TryGetMergeBox(GameObject prefab, int quarterTurns, Vector2 spacing, out BoxCollider source, out Bounds box)
    {
        box = default;
        var colliders = prefab.GetComponentsInChildren<Collider>(true);
        source = colliders.Length == 1 ? colliders[0] as BoxCollider : null;
        if (source == null || !source.enabled || source.isTrigger) return false;

        Matrix4x4 matrix = Matrix4x4.Rotate(Quaternion.Euler(0, quarterTurns * 90, 0))
            * Matrix4x4.Translate(-prefab.transform.position) * source.transform.localToWorldMatrix;
        box = TransformBounds(matrix, new Bounds(source.center, source.size));

        // A tilted box has bounds bigger than itself.
        Vector3 scaled = Vector3.Scale(source.size, source.transform.lossyScale);
        float volume = Mathf.Abs(scaled.x * scaled.y * scaled.z);
        if (box.size.x * box.size.y * box.size.z > volume * 1.01f) return false;

        Vector2 step = quarterTurns % 2 == 1 ? new Vector2(spacing.y, spacing.x) : spacing;
        return box.size.x >= step.x - 0.01f && box.size.z >= step.y - 0.01f;
    }

    static Bounds TransformBounds(Matrix4x4 matrix, Bounds local)
    {
        var result = new Bounds(matrix.MultiplyPoint3x4(local.center), Vector3.zero);
        for (int i = 0; i < 8; i++)
        {
            var corner = new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1);
            result.Encapsulate(matrix.MultiplyPoint3x4(local.center + Vector3.Scale(local.extents, corner)));
        }
        return result;
    }

    static Bounds GetWorldBounds(GameObject go)
    {
        var renderers = go.GetComponentsInChildren<Renderer>();
        Bounds bounds = renderers[0].bounds;
        foreach (var r in renderers) bounds.Encapsulate(r.bounds);
        return bounds;
    }

    /// <summary>
    /// Pivot positions for whole blocks filling the rectangle from start towards end.
    /// Empty unless the drag covers at least half a block. Step is signed by drag direction.
    /// </summary>
    internal static List<Vector3> GetPositions(GameObject prefab, Vector3 start, Vector3 end, Vector2 spacing, int quarterTurns,
        out Vector2 step, out Vector2Int count)
    {
        var positions = new List<Vector3>();
        bool swap = quarterTurns % 2 == 1;
        Vector2 size = swap ? new Vector2(spacing.y, spacing.x) : spacing;
        Vector3 drag = end - start;
        step = new Vector2(drag.x < 0 ? -size.x : size.x, drag.z < 0 ? -size.y : size.y);
        count = new Vector2Int(Mathf.RoundToInt(Mathf.Abs(drag.x) / size.x), Mathf.RoundToInt(Mathf.Abs(drag.z) / size.y));
        if (count == Vector2Int.zero) return positions;
        count = Vector2Int.Max(count, Vector2Int.one);

        // Too many to place: return a list just over the limit, so a huge drag stays cheap.
        long total = (long)count.x * count.y;
        if (total > MaxBlocks)
        {
            positions.AddRange(Enumerable.Repeat(start, MaxBlocks + 1));
            return positions;
        }

        Vector2 center = GetCell(prefab).center;
        Vector3 pivotOffset = Quaternion.Euler(0, quarterTurns * 90, 0) * new Vector3(center.x, 0, center.y);
        for (int ix = 0; ix < count.x; ix++)
            for (int iz = 0; iz < count.y; iz++)
                positions.Add(start + new Vector3((ix + 0.5f) * step.x, 0, (iz + 0.5f) * step.y) - pivotOffset);
        return positions;
    }

    /// <summary>
    /// Places the blocks under one new parent, as a single undo step. Returns how many were placed.
    /// Given a mergeSource (see TryGetMergeBox), the parent gets one collider covering every block,
    /// unless some were skipped, as it would then cover the holes too.
    /// </summary>
    internal static int Fill(GameObject prefab, List<Vector3> positions, int quarterTurns, bool skipOccupied,
        BoxCollider mergeSource = null, Bounds mergeBox = default)
    {
        int requested = positions.Count;
        Quaternion turn = Quaternion.Euler(0, quarterTurns * 90, 0);
        if (skipOccupied)
        {
            Bounds local = GetSolidBounds(prefab, turn);
            Bounds[] existing = StageUtility.GetCurrentStageHandle().FindComponentsOfType<Renderer>()
                .Where(r => r is MeshRenderer or SkinnedMeshRenderer).Select(r => r.bounds).ToArray();
            positions = positions.Where(p =>
            {
                var bounds = new Bounds(local.center + p, local.size);
                return !existing.Any(b => b.Intersects(bounds));
            }).ToList();
        }
        if (positions.Count == 0) return 0;

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName($"Fill {prefab.name}");
        var parent = new GameObject(prefab.name + ParentSuffix);
        StageUtility.PlaceGameObjectInCurrentStage(parent);
        parent.transform.position = positions[0];
        foreach (Vector3 position in positions)
        {
            var block = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent.transform);
            block.transform.SetPositionAndRotation(position, turn * prefab.transform.rotation);
        }
        if (mergeSource != null && positions.Count == requested)
            MergeColliders(parent, positions, mergeSource, mergeBox);
        Undo.RegisterCreatedObjectUndo(parent, $"Fill {prefab.name}");
        Undo.IncrementCurrentGroup();
        return positions.Count;
    }

    static void MergeColliders(GameObject parent, List<Vector3> positions, BoxCollider source, Bounds box)
    {
        // Turned off rather than removed, so erasing can bring them back.
        foreach (var collider in parent.GetComponentsInChildren<BoxCollider>())
        {
            collider.enabled = false;
            PrefabUtility.RecordPrefabInstancePropertyModifications(collider);
        }

        var total = new Bounds(positions[0] + box.center, box.size);
        foreach (Vector3 position in positions) total.Encapsulate(new Bounds(position + box.center, box.size));

        parent.layer = source.gameObject.layer;
        parent.tag = source.gameObject.tag;
        var merged = parent.AddComponent<BoxCollider>();
        merged.center = total.center - parent.transform.position;
        merged.size = total.size;
        merged.sharedMaterial = source.sharedMaterial;
    }

    /// <summary>The grid cell (X, Z) a prefab takes up, and where its centre is relative to the pivot.</summary>
    internal static (Vector2 center, Vector2 size) GetCell(GameObject prefab)
    {
        Bounds b = GetBounds(prefab, Quaternion.identity);
        var x = GetCellAxis(b.min.x, b.max.x);
        var z = GetCellAxis(b.min.z, b.max.z);
        return (new Vector2(x.center, z.center), new Vector2(x.size, z.size));
    }

    static (float center, float size) GetCellAxis(float min, float max)
    {
        // Small pieces such as fences sit off-centre inside a 1x1 cell around their pivot.
        float reach = Mathf.Max(-min, max);
        if (reach * 2 <= 1 + SizeTolerance) return (0, CellSize(reach * 2));
        return (Mathf.Round((min + max) / 2 / GridSize) * GridSize, CellSize(max - min));
    }

    static float CellSize(float size) =>
        Mathf.Max(1, Mathf.CeilToInt((size - SizeTolerance) / GridSize)) * GridSize;

    // Shrunk so that touching neighbours, snow lips and overhanging drips don't count as overlaps.
    static Bounds GetSolidBounds(GameObject prefab, Quaternion turn)
    {
        Bounds b = GetBounds(prefab, turn);
        if (b.min.y > -0.2f && b.min.y < 0) b.SetMinMax(new Vector3(b.min.x, 0, b.min.z), b.max);
        b.size -= new Vector3(Mathf.Min(0.3f, b.size.x / 2), Mathf.Min(0.4f, b.size.y / 2), Mathf.Min(0.3f, b.size.z / 2));
        return b;
    }

    static Bounds GetBounds(GameObject prefab, Quaternion turn)
    {
        Matrix4x4 toPivot = Matrix4x4.Rotate(turn) * Matrix4x4.Translate(-prefab.transform.position);
        Bounds? result = null;
        foreach (var renderer in prefab.GetComponentsInChildren<Renderer>())
        {
            Matrix4x4 matrix = toPivot * renderer.transform.localToWorldMatrix;
            Bounds local = renderer.localBounds;
            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1);
                Vector3 point = matrix.MultiplyPoint3x4(local.center + Vector3.Scale(local.extents, corner));
                if (result is Bounds b) { b.Encapsulate(point); result = b; }
                else result = new Bounds(point, Vector3.zero);
            }
        }
        return result ?? new Bounds(Vector3.zero, Vector3.one);
    }
}
