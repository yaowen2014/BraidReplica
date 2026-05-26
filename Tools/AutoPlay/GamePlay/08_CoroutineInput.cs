//!timeout=30s
public static class InputTest {
    static void Press(UnityEngine.InputSystem.Key k) {
        LambdaLabs.UnityAgentInput.InputAbility.PressKey(k);
    }
    static void Release(UnityEngine.InputSystem.Key k) {
        LambdaLabs.UnityAgentInput.InputAbility.ReleaseKey(k);
    }
    public static System.Collections.IEnumerator Run() {
        var K = typeof(UnityEngine.InputSystem.Key);
        var W = UnityEngine.InputSystem.Key.W;
        var A = UnityEngine.InputSystem.Key.A;
        var S = UnityEngine.InputSystem.Key.S;
        var D = UnityEngine.InputSystem.Key.D;

        // WASD
        Press(W); yield return new WaitForSecondsRealtime(0.5f);
        Release(W); yield return null;
        Press(A); yield return new WaitForSecondsRealtime(0.5f);
        Release(A); yield return null;
        Press(S); yield return new WaitForSecondsRealtime(0.5f);
        Release(S); yield return null;
        Press(D); yield return new WaitForSecondsRealtime(0.5f);
        Release(D); yield return null;

        // 12345
        var digits = new[] {
            UnityEngine.InputSystem.Key.Digit1,
            UnityEngine.InputSystem.Key.Digit2,
            UnityEngine.InputSystem.Key.Digit3,
            UnityEngine.InputSystem.Key.Digit4,
            UnityEngine.InputSystem.Key.Digit5
        };
        foreach (var d in digits) {
            Press(d); yield return new WaitForSecondsRealtime(0.3f);
            Release(d); yield return new WaitForSecondsRealtime(0.2f);
        }

        yield return "coroutine input test done";
    }
}
