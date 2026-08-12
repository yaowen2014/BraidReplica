using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Overlays;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

/// <summary>
/// Extends Scene View box selection by mapping supported composite environment objects to editable roots.
/// Other objects retain Unity's native selection results.
/// </summary>
[InitializeOnLoad]
internal static class EnvironmentRootBoxSelection
{
    private const string EnabledPreferenceKey = "BraidReplica.EnvironmentRootBoxSelection.Enabled";
    private const string MenuPath = "Tools/Environment/Root Box Select";
    private const float DragThreshold = 6f;

    private static DragState dragState;

    internal static bool Enabled
    {
        get => EditorPrefs.GetBool(EnabledPreferenceKey, true);
        set
        {
            EditorPrefs.SetBool(EnabledPreferenceKey, value);
            SceneView.RepaintAll();
        }
    }

    static EnvironmentRootBoxSelection()
    {
        SceneView.duringSceneGui -= OnSceneGui;
        SceneView.duringSceneGui += OnSceneGui;
        EditorApplication.update -= CancelDragWhenPointerLeavesSceneView;
        EditorApplication.update += CancelDragWhenPointerLeavesSceneView;
    }

    [MenuItem(MenuPath)]
    private static void ToggleEnabled()
    {
        Enabled = !Enabled;
    }

    [MenuItem(MenuPath, true)]
    private static bool ToggleEnabledValidate()
    {
        Menu.SetChecked(MenuPath, Enabled);
        return true;
    }

    internal static GameObject ResolveRoot(GameObject candidate)
    {
        if (candidate == null)
        {
            return null;
        }

        GameObject resolvedRoot = null;
        var transform = candidate.transform;
        while (transform != null)
        {
            var gameObject = transform.gameObject;
            if (gameObject.GetComponent<VariableHeightLadder>() != null ||
                gameObject.GetComponent<VariableWidthFence>() != null ||
                gameObject.GetComponent<VariableWidthWideFence>() != null ||
                gameObject.GetComponent<VariableWidthOneWayPlatform>() != null ||
                gameObject.GetComponent<SolidMovingPlatform>() != null ||
                gameObject.GetComponent<SolidObstacleMarker>() != null ||
                gameObject.GetComponent<LeverSwitch2D>() != null)
            {
                // Some prefab variants contain a supporting environment component
                // below their own root (for example WideFence's TailFence). The
                // outermost matching component is the editable object users expect.
                resolvedRoot = gameObject;
            }

            transform = transform.parent;
        }

        return resolvedRoot;
    }

    internal static bool TryGetSelectionBounds(GameObject root, out Bounds bounds)
    {
        bounds = default;
        if (root == null)
        {
            return false;
        }

        var hasBounds = false;
        foreach (var spriteRenderer in root.GetComponentsInChildren<SpriteRenderer>(true))
        {
            if (spriteRenderer == null || !spriteRenderer.enabled || !spriteRenderer.gameObject.activeInHierarchy)
            {
                continue;
            }

            Encapsulate(ref bounds, ref hasBounds, spriteRenderer.bounds);
        }

        foreach (var collider in root.GetComponentsInChildren<Collider2D>(true))
        {
            if (collider == null || !collider.enabled || !collider.gameObject.activeInHierarchy)
            {
                continue;
            }

            Encapsulate(ref bounds, ref hasBounds, collider.bounds);
        }

        return hasBounds;
    }

    private static void OnSceneGui(SceneView sceneView)
    {
        var currentEvent = Event.current;
        var controlId = GUIUtility.GetControlID(FocusType.Passive);
        if (!Enabled || currentEvent.alt)
        {
            CancelDrag(sceneView, controlId);
            return;
        }

        if (currentEvent.type == EventType.Layout)
        {
            HandleUtility.AddDefaultControl(controlId);
            return;
        }

        switch (currentEvent.type)
        {
            // AddDefaultControl only wins when no Scene View control (such as a
            // Move/Rotate/Scale handle) is closer to the pointer. Do not consume
            // input that belongs to one of those controls.
            case EventType.MouseDown when currentEvent.button == 0 &&
                                         GUIUtility.hotControl == 0 &&
                                         HandleUtility.nearestControl == controlId:
                GUIUtility.hotControl = controlId;
                dragState = new DragState(sceneView, currentEvent.mousePosition, controlId);
                currentEvent.Use();
                break;

            case EventType.MouseDrag when GUIUtility.hotControl == controlId && dragState.IsFor(sceneView):
                dragState = dragState.Update(currentEvent.mousePosition);
                sceneView.Repaint();
                currentEvent.Use();
                break;

            case EventType.MouseUp when currentEvent.button == 0 &&
                                       GUIUtility.hotControl == controlId &&
                                       dragState.IsFor(sceneView):
                FinishSelection(currentEvent, sceneView);
                GUIUtility.hotControl = 0;
                currentEvent.Use();
                break;

            // Releasing the mouse outside Scene View does not send MouseUp back
            // to this window. These events are cancellation paths: clear our own
            // drag state without applying a partial selection rectangle.
            case EventType.MouseLeaveWindow:
            case EventType.Ignore:
                CancelDrag(sceneView, controlId);
                break;

            case EventType.Repaint when dragState.IsFor(sceneView) && dragState.IsDragging:
                DrawSelectionRectangle(dragState.Rectangle);
                break;
        }
    }

    private static void CancelDrag(SceneView sceneView, int controlId)
    {
        if (GUIUtility.hotControl != controlId || !dragState.IsFor(sceneView))
        {
            return;
        }

        GUIUtility.hotControl = 0;
        dragState = default;
        sceneView.Repaint();
    }

    private static void CancelDragWhenPointerLeavesSceneView()
    {
        if (!dragState.IsActive || EditorWindow.mouseOverWindow == dragState.SceneView)
        {
            return;
        }

        // MouseLeaveWindow is not sent while a mouse button is held. Polling the
        // editor's hovered window closes the gap where MouseUp is released outside
        // the Scene View and is never delivered back to this control.
        CancelDrag(dragState.SceneView, dragState.ControlId);
    }

    private static void FinishSelection(Event currentEvent, SceneView sceneView)
    {
        var isToggle = EditorGUI.actionKey;
        var isAdditive = currentEvent.shift && !isToggle;
        if (dragState.IsDragging)
        {
            var roots = FindRootsInRectangle(sceneView, dragState.Rectangle);
            ApplySelection(roots, isToggle, isAdditive);
        }
        else
        {
            var picked = HandleUtility.PickGameObject(currentEvent.mousePosition, false);
            var root = ResolveRoot(picked);
            if (root != null)
            {
                ApplySelection(new[] { root }, isToggle, isAdditive);
            }
            else if (picked != null)
            {
                ApplySelection(new[] { picked }, isToggle, isAdditive);
            }
            else if (TryFindEnvironmentRootAtPosition(sceneView, currentEvent.mousePosition, out var colliderRoot))
            {
                // Invisible environment objects, such as SolidTerrain2D, have no
                // renderer for PickGameObject to hit. Fall back to their actual
                // Collider2D geometry without changing normal scene picking.
                ApplySelection(new[] { colliderRoot }, isToggle, isAdditive);
            }
            else if (!isToggle && !isAdditive)
            {
                Selection.objects = System.Array.Empty<Object>();
            }
        }

        dragState = default;
        sceneView.Repaint();
    }

    private static List<GameObject> FindRootsInRectangle(SceneView sceneView, Rect selectionRectangle)
    {
        // Start with Unity's native rectangle-pick result so ordinary scene
        // objects (for example enemies and cannons) never need to be listed in
        // the root-mapping whitelist below.
        var roots = new HashSet<GameObject>();
        foreach (var pickedObject in HandleUtility.PickRectObjects(selectionRectangle))
        {
            if (pickedObject != null)
            {
                roots.Add(ResolveRoot(pickedObject) ?? pickedObject);
            }
        }

        // Native picking can miss a composite object when only a generated
        // visual or a thin collider intersects the rectangle. Supplement it
        // with the complete bounds of supported root-mapped objects.
        foreach (var root in FindEnvironmentRoots())
        {
            if (!IsSelectableInCurrentScene(root) || !TryGetSelectionBounds(root, out var bounds))
            {
                continue;
            }

            if (TryProjectBounds(sceneView, bounds, out var projectedBounds) && selectionRectangle.Overlaps(projectedBounds, true))
            {
                roots.Add(root);
            }
        }

        return roots.ToList();
    }

    private static bool TryFindEnvironmentRootAtPosition(SceneView sceneView, Vector2 mousePosition, out GameObject root)
    {
        root = null;
        if (sceneView == null || sceneView.camera == null)
        {
            return false;
        }

        var ray = HandleUtility.GUIPointToWorldRay(mousePosition);
        var closestHitDistance = float.PositiveInfinity;
        foreach (var candidateRoot in FindEnvironmentRoots())
        {
            if (!IsSelectableInCurrentScene(candidateRoot))
            {
                continue;
            }

            foreach (var collider in candidateRoot.GetComponentsInChildren<Collider2D>(true))
            {
                if (collider == null || !collider.enabled || !collider.gameObject.activeInHierarchy)
                {
                    continue;
                }

                var colliderPlane = new Plane(
                    collider.transform.forward,
                    collider.transform.TransformPoint(collider.offset));
                if (!colliderPlane.Raycast(ray, out var hitDistance) || hitDistance >= closestHitDistance)
                {
                    continue;
                }

                var hitPoint = ray.GetPoint(hitDistance);
                if (!collider.OverlapPoint(hitPoint))
                {
                    continue;
                }

                root = candidateRoot;
                closestHitDistance = hitDistance;
            }
        }

        return root != null;
    }

    private static IEnumerable<GameObject> FindEnvironmentRoots()
    {
        var roots = new HashSet<GameObject>();
        AddRoots(Object.FindObjectsByType<VariableHeightLadder>(FindObjectsInactive.Include, FindObjectsSortMode.None), roots);
        AddRoots(Object.FindObjectsByType<VariableWidthFence>(FindObjectsInactive.Include, FindObjectsSortMode.None), roots);
        AddRoots(Object.FindObjectsByType<VariableWidthWideFence>(FindObjectsInactive.Include, FindObjectsSortMode.None), roots);
        AddRoots(Object.FindObjectsByType<VariableWidthOneWayPlatform>(FindObjectsInactive.Include, FindObjectsSortMode.None), roots);
        AddRoots(Object.FindObjectsByType<SolidMovingPlatform>(FindObjectsInactive.Include, FindObjectsSortMode.None), roots);
        AddRoots(Object.FindObjectsByType<SolidObstacleMarker>(FindObjectsInactive.Include, FindObjectsSortMode.None), roots);
        AddRoots(Object.FindObjectsByType<LeverSwitch2D>(FindObjectsInactive.Include, FindObjectsSortMode.None), roots);
        return roots;
    }

    private static void AddRoots<T>(IEnumerable<T> components, ISet<GameObject> roots) where T : Component
    {
        foreach (var component in components)
        {
            if (component != null)
            {
                var root = ResolveRoot(component.gameObject);
                if (root != null)
                {
                    roots.Add(root);
                }
            }
        }
    }

    private static bool IsSelectableInCurrentScene(GameObject root)
    {
        if (root == null || !root.activeInHierarchy || !root.scene.IsValid() || !root.scene.isLoaded)
        {
            return false;
        }

        var prefabStage = PrefabStageUtility.GetCurrentPrefabStage();
        if (prefabStage != null)
        {
            if (root.scene != prefabStage.scene)
            {
                return false;
            }
        }
        else if (root.scene != SceneManager.GetActiveScene())
        {
            return false;
        }

        return !SceneVisibilityManager.instance.IsHidden(root) &&
               !SceneVisibilityManager.instance.IsPickingDisabled(root);
    }

    private static bool TryProjectBounds(SceneView sceneView, Bounds bounds, out Rect projectedBounds)
    {
        projectedBounds = default;
        if (sceneView.camera == null)
        {
            return false;
        }

        var minimum = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
        var maximum = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
        foreach (var corner in GetBoundsCorners(bounds))
        {
            var point = HandleUtility.WorldToGUIPoint(corner);
            minimum = Vector2.Min(minimum, point);
            maximum = Vector2.Max(maximum, point);
        }

        projectedBounds = Rect.MinMaxRect(minimum.x, minimum.y, maximum.x, maximum.y);
        return projectedBounds.width > 0f || projectedBounds.height > 0f;
    }

    private static IEnumerable<Vector3> GetBoundsCorners(Bounds bounds)
    {
        var minimum = bounds.min;
        var maximum = bounds.max;
        yield return new Vector3(minimum.x, minimum.y, minimum.z);
        yield return new Vector3(minimum.x, minimum.y, maximum.z);
        yield return new Vector3(minimum.x, maximum.y, minimum.z);
        yield return new Vector3(minimum.x, maximum.y, maximum.z);
        yield return new Vector3(maximum.x, minimum.y, minimum.z);
        yield return new Vector3(maximum.x, minimum.y, maximum.z);
        yield return new Vector3(maximum.x, maximum.y, minimum.z);
        yield return new Vector3(maximum.x, maximum.y, maximum.z);
    }

    private static void ApplySelection(IEnumerable<GameObject> roots, bool isToggle, bool isAdditive)
    {
        var selected = Selection.objects.Where(selectedObject => selectedObject != null).ToList();
        var targets = roots.Where(root => root != null).Distinct().Cast<Object>().ToList();

        if (isToggle)
        {
            foreach (var target in targets)
            {
                if (selected.Contains(target))
                {
                    selected.Remove(target);
                }
                else
                {
                    selected.Add(target);
                }
            }
        }
        else if (isAdditive)
        {
            foreach (var target in targets)
            {
                if (!selected.Contains(target))
                {
                    selected.Add(target);
                }
            }
        }
        else
        {
            selected = targets;
        }

        Selection.objects = selected.ToArray();
    }

    private static void DrawSelectionRectangle(Rect rectangle)
    {
        Handles.BeginGUI();
        EditorGUI.DrawRect(rectangle, new Color(0.23f, 0.58f, 1f, 0.14f));
        GUI.Box(rectangle, GUIContent.none, EditorStyles.selectionRect);
        Handles.EndGUI();
    }

    private static void Encapsulate(ref Bounds bounds, ref bool hasBounds, Bounds candidate)
    {
        if (!hasBounds)
        {
            bounds = candidate;
            hasBounds = true;
            return;
        }

        bounds.Encapsulate(candidate.min);
        bounds.Encapsulate(candidate.max);
    }

    private readonly struct DragState
    {
        private readonly SceneView sceneView;
        private readonly Vector2 start;
        private readonly Vector2 current;
        private readonly int controlId;

        public DragState(SceneView sceneView, Vector2 start, int controlId)
        {
            this.sceneView = sceneView;
            this.start = start;
            current = start;
            this.controlId = controlId;
        }

        public bool IsActive => sceneView != null;
        public bool IsDragging => Vector2.Distance(start, current) >= DragThreshold;
        public Rect Rectangle => Rect.MinMaxRect(
            Mathf.Min(start.x, current.x),
            Mathf.Min(start.y, current.y),
            Mathf.Max(start.x, current.x),
            Mathf.Max(start.y, current.y));

        public SceneView SceneView => sceneView;
        public int ControlId => controlId;
        public bool IsFor(SceneView candidate) => sceneView == candidate;

        public DragState Update(Vector2 position) => new DragState(sceneView, start, position, controlId);

        private DragState(SceneView sceneView, Vector2 start, Vector2 current, int controlId)
        {
            this.sceneView = sceneView;
            this.start = start;
            this.current = current;
            this.controlId = controlId;
        }
    }
}

[Overlay(typeof(SceneView), "Root Box Select")]
internal sealed class EnvironmentRootBoxSelectionOverlay : Overlay
{
    public override VisualElement CreatePanelContent()
    {
        var toggle = new Toggle("Enabled") { value = EnvironmentRootBoxSelection.Enabled };
        toggle.tooltip = "Select Ladder, Fence, Moving Platform, One-way Platform and Lever by root when dragging in the Scene View.";
        toggle.RegisterValueChangedCallback(change => EnvironmentRootBoxSelection.Enabled = change.newValue);
        return toggle;
    }
}
