using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
internal static class CameraRegion2DSceneOverlay
{
    static CameraRegion2DSceneOverlay()
    {
        SceneView.duringSceneGui -= DrawRegions;
        SceneView.duringSceneGui += DrawRegions;
    }

    private static void DrawRegions(SceneView sceneView)
    {
        // Drawing only during repaint and registering no controls keeps this overlay
        // purely visual: it cannot consume clicks or participate in Scene View picking.
        if (Event.current.type != EventType.Repaint)
        {
            return;
        }

        var regions = UnityEngine.Object.FindObjectsByType<CameraRegion2D>(FindObjectsSortMode.None);
        foreach (var region in regions)
        {
            if (region == null || !region.gameObject.scene.isLoaded)
            {
                continue;
            }

            DrawRegion(region);
        }
    }

    private static void DrawRegion(CameraRegion2D region)
    {
        var bounds = region.GetSceneViewDisplayBounds();
        var min = bounds.min;
        var max = bounds.max;
        var corners = new[]
        {
            new Vector3(min.x, min.y, bounds.center.z),
            new Vector3(min.x, max.y, bounds.center.z),
            new Vector3(max.x, max.y, bounds.center.z),
            new Vector3(max.x, min.y, bounds.center.z)
        };

        var fill = region.SceneViewDisplayColor;
        var outline = new Color(fill.r, fill.g, fill.b, 0.9f);
        Handles.DrawSolidRectangleWithOutline(corners, fill, outline);
    }
}
