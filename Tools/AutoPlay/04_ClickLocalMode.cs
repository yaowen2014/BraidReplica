// Click "Local Mode" button on MainMenu
var buttons = UnityEngine.Object.FindObjectsByType<UnityEngine.UI.Button>(UnityEngine.FindObjectsSortMode.None);
foreach (var b in buttons) {
    var t = b.GetComponentInChildren<TMPro.TextMeshProUGUI>();
    if (t != null && t.text == "Local Mode") { b.onClick.Invoke(); break; }
}
"Local Mode clicked"
