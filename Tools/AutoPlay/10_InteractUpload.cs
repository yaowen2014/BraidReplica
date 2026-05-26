//!timeout=10s
public static class InteractUpload {
    static void Press(UnityEngine.InputSystem.Key k) => LambdaLabs.UnityAgentInput.InputAbility.PressKey(k);
    static void Release(UnityEngine.InputSystem.Key k) => LambdaLabs.UnityAgentInput.InputAbility.ReleaseKey(k);
    public static System.Collections.IEnumerator Run() {
        // P1 interact: E
        Press(UnityEngine.InputSystem.Key.E);
        yield return new UnityEngine.WaitForSecondsRealtime(0.15f);
        Release(UnityEngine.InputSystem.Key.E);
        yield return new UnityEngine.WaitForSecondsRealtime(0.3f);
        // P2 interact: U
        Press(UnityEngine.InputSystem.Key.U);
        yield return new UnityEngine.WaitForSecondsRealtime(0.15f);
        Release(UnityEngine.InputSystem.Key.U);
        yield return "E+U interact done";
    }
}
