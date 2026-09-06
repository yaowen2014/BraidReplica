using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(CloudPlatformV2Visual))]
public sealed class CloudPlatformV2VisualEditor : Editor
{
    private static readonly string[] EmitterNames = { "中部云团（3~5）", "底部云团（22~25）", "环绕云气（6~21）" };

    public override void OnInspectorGUI()
    {
        EditorGUILayout.HelpBox("Facing 为 Right 时，Emitter 参数按当前本地坐标编辑；Facing 为 Left 时，所有区域和动态云气都会以 prefab 根节点的本地 x = 0 为轴镜像。平台向右时云气相对平台向左，平台向左时云气相对平台向右；平台静止时保持本地向左漂移。选中对象后，可在 Scene 视图拖动彩色区域的中心和右上角来编辑生成范围。", MessageType.Info);
        DrawDefaultInspector();
    }

    private void OnSceneGUI()
    {
        var visual = (CloudPlatformV2Visual)target;
        using (new Handles.DrawingScope(visual.transform.localToWorldMatrix))
        {
            for (var emitterIndex = 0; emitterIndex < EmitterNames.Length; emitterIndex++)
            {
                DrawEmitterRegion(visual, emitterIndex);
            }

            Handles.color = Color.white;
            var facingDirection = visual.CurrentFacing == CloudPlatformV2Visual.Facing.Left ? Vector3.left : Vector3.right;
            Handles.ArrowHandleCap(0, Vector3.zero, Quaternion.FromToRotation(Vector3.right, facingDirection), HandleUtility.GetHandleSize(Vector3.zero) * 0.55f, EventType.Repaint);
            Handles.Label(facingDirection * 0.3f + Vector3.up * 0.18f, $"Facing：{visual.CurrentFacing}\n平台右移时：相对左移\n平台左移时：相对右移");
        }
    }

    private static void DrawEmitterRegion(CloudPlatformV2Visual visual, int emitterIndex)
    {
        var config = visual.GetEmitterConfig(emitterIndex);
        var region = visual.GetSpawnRegion(emitterIndex);
        var color = config.gizmoColor;
        color.a = 0.9f;
        Handles.color = color;
        Handles.DrawWireCube(region.center, region.size);
        Handles.Label(region.center + Vector2.up * (region.height * 0.5f + 0.06f), EmitterNames[emitterIndex]);

        EditorGUI.BeginChangeCheck();
        var movedCenter = Handles.PositionHandle(region.center, Quaternion.identity);
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(visual, "移动云气生成区域");
            region.center = movedCenter;
            visual.SetSpawnRegion(emitterIndex, region);
            EditorUtility.SetDirty(visual);
        }

        var oppositeCorner = new Vector2(region.xMin, region.yMin);
        var editableCorner = new Vector2(region.xMax, region.yMax);
        EditorGUI.BeginChangeCheck();
        var movedCorner = Handles.FreeMoveHandle(editableCorner, HandleUtility.GetHandleSize(editableCorner) * 0.08f, Vector3.zero, Handles.RectangleHandleCap);
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(visual, "缩放云气生成区域");
            var min = Vector2.Min(oppositeCorner, movedCorner);
            var max = Vector2.Max(oppositeCorner, movedCorner);
            visual.SetSpawnRegion(emitterIndex, Rect.MinMaxRect(min.x, min.y, max.x, max.y));
            EditorUtility.SetDirty(visual);
        }
    }
}
