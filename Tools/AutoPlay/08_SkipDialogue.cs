//!timeout=20s
public static class SkipDialogue {
    static void Press(UnityEngine.InputSystem.Key k) => LambdaLabs.UnityAgentInput.InputAbility.PressKey(k);
    static void Release(UnityEngine.InputSystem.Key k) => LambdaLabs.UnityAgentInput.InputAbility.ReleaseKey(k);
    public static System.Collections.IEnumerator Run() {
        // Wait for dialogue to start (up to 10s)
        for (int w = 0; w < 20; w++) {
            var dm = UnityEngine.Object.FindFirstObjectByType<ZombieCrisis.Dialogue.DialogueManager>();
            if (dm != null && dm.IsPlaying) break;
            yield return new UnityEngine.WaitForSecondsRealtime(0.5f);
        }

        // Press Space to advance until dialogue ends
        for (int i = 0; i < 20; i++) {
            var dm = UnityEngine.Object.FindFirstObjectByType<ZombieCrisis.Dialogue.DialogueManager>();
            if (dm != null && !dm.IsPlaying) {
                yield return $"dialogue ended after {i} presses";
                yield break;
            }
            Press(UnityEngine.InputSystem.Key.Space);
            yield return new UnityEngine.WaitForSecondsRealtime(0.15f);
            Release(UnityEngine.InputSystem.Key.Space);
            yield return new UnityEngine.WaitForSecondsRealtime(0.5f);
        }
        yield return "dialogue skip done (max presses reached)";
    }
}
