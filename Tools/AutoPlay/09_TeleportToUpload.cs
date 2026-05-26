// Teleport both players next to UploadDevice
// Note: must disable CharacterController before setting position, otherwise it blocks the move.
var ud = UnityEngine.GameObject.Find("UploadDevice");
var target = ud.transform.position + new UnityEngine.Vector3(0f, 0.89f, 0f);
var names = new[] { "Player_Player1", "Player_Player2" };
var sb = new System.Text.StringBuilder();
foreach (var prefix in names) {
    UnityEngine.GameObject found = null;
    foreach (var go in UnityEngine.Object.FindObjectsByType<UnityEngine.GameObject>(UnityEngine.FindObjectsSortMode.None)) {
        if (go.name.StartsWith(prefix) && !go.name.Contains("StatusBar")) { found = go; break; }
    }
    if (found == null) { sb.AppendLine($"{prefix}: not found"); continue; }
    var cc = found.GetComponent<UnityEngine.CharacterController>();
    cc.enabled = false;
    var offset = prefix.Contains("Player1") ? new UnityEngine.Vector3(-0.5f, 0, 0) : new UnityEngine.Vector3(0.5f, 0, 0);
    found.transform.position = target + offset;
    cc.enabled = true;
    sb.AppendLine($"{found.name}: {found.transform.position}");
}
sb.ToString()
