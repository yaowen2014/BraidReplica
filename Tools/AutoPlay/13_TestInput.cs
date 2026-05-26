//!timeout=30s
public static class TestInput {
    static void Press(UnityEngine.InputSystem.Key k) => LambdaLabs.UnityAgentInput.InputAbility.PressKey(k);
    static void Release(UnityEngine.InputSystem.Key k) => LambdaLabs.UnityAgentInput.InputAbility.ReleaseKey(k);

    public static System.Collections.IEnumerator Run() {
        var sb = new System.Text.StringBuilder();

        // Find players
        UnityEngine.GameObject p1 = null, p2 = null;
        foreach (var go in UnityEngine.Object.FindObjectsByType<UnityEngine.GameObject>(UnityEngine.FindObjectsSortMode.None)) {
            if (go.name.StartsWith("Player_Player1") && !go.name.Contains("StatusBar")) p1 = go;
            if (go.name.StartsWith("Player_Player2") && !go.name.Contains("StatusBar")) p2 = go;
        }
        sb.AppendLine($"P1 before: {p1.transform.position}");
        sb.AppendLine($"P2 before: {p2.transform.position}");

        // P1: WASD (0.3s each)
        var p1Move = new[] { UnityEngine.InputSystem.Key.W, UnityEngine.InputSystem.Key.A, UnityEngine.InputSystem.Key.S, UnityEngine.InputSystem.Key.D };
        foreach (var k in p1Move) {
            Press(k); yield return new UnityEngine.WaitForSecondsRealtime(0.3f);
            Release(k); yield return null;
        }
        sb.AppendLine($"P1 after WASD: {p1.transform.position}");

        // P2: IJKL (0.3s each)
        var p2Move = new[] { UnityEngine.InputSystem.Key.I, UnityEngine.InputSystem.Key.J, UnityEngine.InputSystem.Key.K, UnityEngine.InputSystem.Key.L };
        foreach (var k in p2Move) {
            Press(k); yield return new UnityEngine.WaitForSecondsRealtime(0.3f);
            Release(k); yield return null;
        }
        sb.AppendLine($"P2 after IJKL: {p2.transform.position}");

        // P1: 1234 building select
        var p1Build = new[] { UnityEngine.InputSystem.Key.Digit1, UnityEngine.InputSystem.Key.Digit2, UnityEngine.InputSystem.Key.Digit3, UnityEngine.InputSystem.Key.Digit4 };
        foreach (var k in p1Build) {
            Press(k); yield return new UnityEngine.WaitForSecondsRealtime(0.2f);
            Release(k); yield return new UnityEngine.WaitForSecondsRealtime(0.15f);
        }
        sb.AppendLine("P1 1234 select done");

        // P2: 6789 building select
        var p2Build = new[] { UnityEngine.InputSystem.Key.Digit6, UnityEngine.InputSystem.Key.Digit7, UnityEngine.InputSystem.Key.Digit8, UnityEngine.InputSystem.Key.Digit9 };
        foreach (var k in p2Build) {
            Press(k); yield return new UnityEngine.WaitForSecondsRealtime(0.2f);
            Release(k); yield return new UnityEngine.WaitForSecondsRealtime(0.15f);
        }
        sb.AppendLine("P2 6789 select done");

        // P1: F place, P2: H place
        Press(UnityEngine.InputSystem.Key.F);
        yield return new UnityEngine.WaitForSecondsRealtime(0.15f);
        Release(UnityEngine.InputSystem.Key.F);
        yield return new UnityEngine.WaitForSecondsRealtime(0.2f);
        Press(UnityEngine.InputSystem.Key.H);
        yield return new UnityEngine.WaitForSecondsRealtime(0.15f);
        Release(UnityEngine.InputSystem.Key.H);
        sb.AppendLine("F+H place done");

        sb.AppendLine($"P1 final: {p1.transform.position}");
        sb.AppendLine($"P2 final: {p2.transform.position}");
        yield return sb.ToString();
    }
}
