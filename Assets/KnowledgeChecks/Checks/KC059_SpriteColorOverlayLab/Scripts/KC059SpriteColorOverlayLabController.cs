using UnityEngine;

public sealed class KC059SpriteColorOverlayLabController : MonoBehaviour
{
    [SerializeField] private SpriteColorOverlay interactiveOverlay;
    [SerializeField] private Color selectedColor = new(1f, 0.15f, 0.1f, 0.45f);

    private void OnGUI()
    {
        if (interactiveOverlay == null)
        {
            return;
        }

        var area = new Rect(16f, Screen.height - 130f, 620f, 114f);
        GUI.Box(area, GUIContent.none);
        GUILayout.BeginArea(new Rect(area.x + 12f, area.y + 10f, area.width - 24f, area.height - 20f));
        GUILayout.Label("KC059 · Sprite Color Overlay — MaterialPropertyBlock preview");

        GUILayout.BeginHorizontal();
        GUILayout.Label("Color", GUILayout.Width(42f));
        if (GUILayout.Button("Red", GUILayout.Width(70f))) selectedColor = new Color(1f, 0.15f, 0.1f, selectedColor.a);
        if (GUILayout.Button("Blue", GUILayout.Width(70f))) selectedColor = new Color(0.1f, 0.55f, 1f, selectedColor.a);
        if (GUILayout.Button("Gold", GUILayout.Width(70f))) selectedColor = new Color(1f, 0.72f, 0.12f, selectedColor.a);
        if (GUILayout.Button("Clear", GUILayout.Width(70f))) selectedColor.a = 0f;
        GUILayout.EndHorizontal();

        GUILayout.BeginHorizontal();
        GUILayout.Label($"Opacity: {selectedColor.a:0.00}", GUILayout.Width(105f));
        selectedColor.a = GUILayout.HorizontalSlider(selectedColor.a, 0f, 1f, GUILayout.Width(230f));
        interactiveOverlay.SetOverlay(selectedColor);
        GUILayout.EndHorizontal();
        GUILayout.EndArea();
    }
}
