using UnityEngine;

[DisallowMultipleComponent]
public sealed class KC027ParallaxRewindDiagnostics : MonoBehaviour
{
    [SerializeField] private ParallaxLayer targetLayer;

    private void OnGUI()
    {
        if (targetLayer == null)
        {
            return;
        }

        GUILayout.BeginArea(new Rect(14f, 14f, 390f, 126f), GUI.skin.box);
        GUILayout.Label("KC027 · ActivateNearViewport Rewind Validation");
        GUILayout.Label($"Layer: {targetLayer.name}");
        GUILayout.Label($"Activation: {(targetLayer.IsActivated ? "Activated" : "Waiting")}");
        GUILayout.Label($"Local X: {targetLayer.transform.localPosition.x:0.000}    Activation Camera ΔX: {targetLayer.ActivationCameraDeltaX:0.000}");

        var rewindManager = TimeRewindManager.Instance;
        GUILayout.Label($"Time Rewind: {(rewindManager != null && rewindManager.IsRewinding ? "Restoring history" : "Live simulation")}");
        GUILayout.Label("Move right to activate DelayedFiniteAccent, then hold Left/Right Shift to rewind before activation.");
        GUILayout.EndArea();
    }
}
