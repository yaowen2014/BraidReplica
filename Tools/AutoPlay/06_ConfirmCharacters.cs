//!timeout=10s
public static class ConfirmCharacters {
    static void Press(UnityEngine.InputSystem.Key k) => LambdaLabs.UnityAgentInput.InputAbility.PressKey(k);
    static void Release(UnityEngine.InputSystem.Key k) => LambdaLabs.UnityAgentInput.InputAbility.ReleaseKey(k);
    public static System.Collections.IEnumerator Run() {
        // Press F and H twice to ensure both players confirm
        for (int i = 0; i < 2; i++) {
            Press(UnityEngine.InputSystem.Key.F);
            yield return new UnityEngine.WaitForSecondsRealtime(0.15f);
            Release(UnityEngine.InputSystem.Key.F);
            yield return new UnityEngine.WaitForSecondsRealtime(0.3f);
            Press(UnityEngine.InputSystem.Key.H);
            yield return new UnityEngine.WaitForSecondsRealtime(0.15f);
            Release(UnityEngine.InputSystem.Key.H);
            yield return new UnityEngine.WaitForSecondsRealtime(0.5f);
        }
        yield return "F+H confirm done";
    }
}
