using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

[InitializeOnLoad]
internal static class SolidTerrain2DSceneOverlay
{
    private static readonly Color OutlineColor = new(0.2f, 1f, 0.55f, 0.95f);
    private const float OutlineWidth = 3f;

    static SolidTerrain2DSceneOverlay()
    {
        SceneView.duringSceneGui -= DrawSolidTerrainOutlines;
        SceneView.duringSceneGui += DrawSolidTerrainOutlines;
    }

    private static void DrawSolidTerrainOutlines(SceneView sceneView)
    {
        // Keep this overlay visual only: it neither captures Scene View input nor
        // creates renderer components that could be visible outside the editor.
        if (Event.current.type != EventType.Repaint)
        {
            return;
        }

        var markers = Object.FindObjectsByType<SolidObstacleMarker>(FindObjectsSortMode.None);
        var previousColor = Handles.color;
        var previousZTest = Handles.zTest;

        try
        {
            Handles.color = OutlineColor;
            Handles.zTest = CompareFunction.Always;

            foreach (var marker in markers)
            {
                var collider = marker.GetComponent<PolygonCollider2D>();
                if (collider == null || !collider.enabled)
                {
                    continue;
                }

                DrawColliderPaths(collider);
            }
        }
        finally
        {
            Handles.color = previousColor;
            Handles.zTest = previousZTest;
        }
    }

    private static void DrawColliderPaths(PolygonCollider2D collider)
    {
        for (var pathIndex = 0; pathIndex < collider.pathCount; pathIndex++)
        {
            var path = collider.GetPath(pathIndex);
            if (path.Length < 2)
            {
                continue;
            }

            var worldPath = new Vector3[path.Length + 1];
            for (var pointIndex = 0; pointIndex < path.Length; pointIndex++)
            {
                var localPoint = path[pointIndex] + collider.offset;
                worldPath[pointIndex] = collider.transform.TransformPoint(localPoint);
            }

            worldPath[^1] = worldPath[0];
            Handles.DrawAAPolyLine(OutlineWidth, worldPath);
        }
    }
}
