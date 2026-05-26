//!timeout=10s
public static class SelectLevel {
    static void Press(UnityEngine.InputSystem.Key k) => LambdaLabs.UnityAgentInput.InputAbility.PressKey(k);
    static void Release(UnityEngine.InputSystem.Key k) => LambdaLabs.UnityAgentInput.InputAbility.ReleaseKey(k);
    public static System.Collections.IEnumerator Run() {
        // Press U to confirm level selection
        Press(UnityEngine.InputSystem.Key.U);
        yield return new UnityEngine.WaitForSecondsRealtime(0.15f);
        Release(UnityEngine.InputSystem.Key.U);
        yield return "U level select done";
    }
}
