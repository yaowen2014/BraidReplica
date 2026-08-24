using UnityEngine;

public sealed class KC054SpriteCropFeatherLabController : MonoBehaviour
{
    [SerializeField] private SpriteCropFeather[] interactiveInstances;
    [SerializeField] private int selectedInstance;

    private void OnGUI()
    {
        if (interactiveInstances == null || interactiveInstances.Length == 0)
        {
            return;
        }

        selectedInstance = Mathf.Clamp(selectedInstance, 0, interactiveInstances.Length - 1);
        var target = interactiveInstances[selectedInstance];
        if (target == null)
        {
            return;
        }

        var area = new Rect(16f, Screen.height - 158f, 660f, 142f);
        GUI.Box(area, GUIContent.none);
        GUILayout.BeginArea(new Rect(area.x + 12f, area.y + 10f, area.width - 24f, area.height - 20f));
        GUILayout.Label("KC054 · Sprite Crop Feather Lab — runtime parameter preview");
        selectedInstance = GUILayout.Toolbar(selectedInstance, new[] { "Top", "Bottom", "Left", "Right", "Hard / Linear / Smooth", "Flip", "Atlas" });
        selectedInstance = Mathf.Clamp(selectedInstance, 0, interactiveInstances.Length - 1);
        target = interactiveInstances[selectedInstance];
        if (target != null)
        {
            var side = GUILayout.Toolbar((int)target.Side, new[] { "Top", "Bottom", "Left", "Right" });
            target.Side = (SpriteCropFeather.CropSide)side;

            GUILayout.BeginHorizontal();
            GUILayout.Label($"Crop: {target.CropPixels:0}px", GUILayout.Width(130f));
            target.CropPixels = GUILayout.HorizontalSlider(target.CropPixels, 0f, 360f, GUILayout.Width(220f));
            GUILayout.Label($"Feather: {target.FeatherPixels:0}px", GUILayout.Width(145f));
            target.FeatherPixels = GUILayout.HorizontalSlider(target.FeatherPixels, 0f, 220f, GUILayout.Width(140f));
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label("Curve", GUILayout.Width(44f));
            target.Mode = (SpriteCropFeather.FeatherMode)GUILayout.Toolbar((int)target.Mode, new[] { "Linear", "SmoothStep" }, GUILayout.Width(180f));
            if (GUILayout.Button("Reset selected", GUILayout.Width(120f)))
            {
                target.CropPixels = 80f;
                target.FeatherPixels = 48f;
                target.Mode = SpriteCropFeather.FeatherMode.SmoothStep;
            }
            GUILayout.EndHorizontal();
        }
        GUILayout.EndArea();
    }
}
