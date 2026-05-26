//!timeout=5m
public static class AutoPlay {
    static void Press(UnityEngine.InputSystem.Key k) => LambdaLabs.UnityAgentInput.InputAbility.PressKey(k);
    static void Release(UnityEngine.InputSystem.Key k) => LambdaLabs.UnityAgentInput.InputAbility.ReleaseKey(k);
    static int CountSpawnedPlayers() {
        int playerCount = 0;
        foreach (var go in UnityEngine.Object.FindObjectsByType<UnityEngine.GameObject>(UnityEngine.FindObjectsSortMode.None))
            if (go.name.StartsWith("Player_Player") && !go.name.Contains("StatusBar")) playerCount++;

        return playerCount;
    }

    static UnityEngine.GameObject FindSpawnedPlayer(string prefix) {
        foreach (var go in UnityEngine.Object.FindObjectsByType<UnityEngine.GameObject>(UnityEngine.FindObjectsSortMode.None)) {
            if (go.name.StartsWith(prefix) && !go.name.Contains("StatusBar")) return go;
        }

        return null;
    }

    static string DescribeSpawnState() {
        var activeScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
        int playerCount = CountSpawnedPlayers();
        var gm = ZombieCrisis.Core.GameManager.Instance;
        string gameState = gm != null ? gm.CurrentState.ToString() : "no GM";
        string player1Name = gm != null && gm.Player1 != null ? gm.Player1.name : "null";
        string player2Name = gm != null && gm.Player2 != null ? gm.Player2.name : "null";
        return $"scene={activeScene}, spawnedPlayers={playerCount}, gameState={gameState}, gm.Player1={player1Name}, gm.Player2={player2Name}";
    }

    static System.Collections.IEnumerator Tap(UnityEngine.InputSystem.Key k, float hold = 0.15f) {
        Press(k);
        yield return new UnityEngine.WaitForSecondsRealtime(hold);
        Release(k);
        yield return new UnityEngine.WaitForSecondsRealtime(0.1f);
    }

    static void Log(string msg) => UnityEngine.Debug.Log($"[AutoPlay] {msg}");

    // Assumes Play Mode is already active on MainMenu scene.
    // Enter Play Mode before loading this class (domain reload wipes class definitions).
    public static System.Collections.IEnumerator Run() {
        var sb = new System.Text.StringBuilder();
        Log("Starting (Play Mode should already be active)");

        // --- Pre-flight: ensure SceneTransitionManager exists ---
        ZombieCrisis.Core.SceneTransitionManager.Ensure();
        Log("SceneTransitionManager ensured");

        // --- 4. Click Local Mode via MainMenu component ---
        // (button.onClick has 0 persistent listeners; runtime listeners are added in Start)
        // Reset _isStartingGame in case a previous run left it true.
        var mm = UnityEngine.Object.FindFirstObjectByType<ZombieCrisis.UI.MainMenu>();
        if (mm == null) { Log("ERROR: MainMenu component not found"); yield return "ERROR: MainMenu not found"; yield break; }
        var flagField = mm.GetType().GetField("_isStartingGame",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        if (flagField != null) flagField.SetValue(mm, false);

        mm.GetType().GetMethod("OnLocalModeClicked",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic
        ).Invoke(mm, null);
        Log("OnLocalModeClicked invoked");
        yield return new UnityEngine.WaitForSecondsRealtime(2f);

        // --- 5. Click New Game (only if SaveSlotSelectionUI is showing) ---
        var ui = UnityEngine.Object.FindFirstObjectByType<ZombieCrisis.UI.SaveSlotSelectionUI>();
        if (ui != null && ui.gameObject.activeInHierarchy) {
            var newGameMethod = ui.GetType().GetMethod("OnNewGameClicked",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            if (newGameMethod != null) {
                newGameMethod.Invoke(ui, null);
                Log("New Game clicked");
            }
            yield return new UnityEngine.WaitForSecondsRealtime(3f);

            // --- 6. Confirm characters (F + H, twice for reliability) ---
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
            Log("Characters confirmed (F+H)");
        } else {
            // SaveSlotManager is null — OnLocalModeClicked called LaunchIntoGame directly
            Log("No save-slot UI; LaunchIntoGame was called directly");
        }

        // --- 7. Wait for Lab ---
        for (int i = 0; i < 120; i++) {
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == "Labhub") break;
            if (i % 15 == 0) Log($"Waiting for Labhub... scene={UnityEngine.SceneManagement.SceneManager.GetActiveScene().name} t={i}s");
            yield return new UnityEngine.WaitForSecondsRealtime(1f);
        }
        var sceneName = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
        Log($"Scene: {sceneName}");
        if (sceneName != "Labhub") { yield return $"STUCK: never reached Labhub (at {sceneName})"; yield break; }

        // --- 7b. Wait for players to spawn (FishNet needs time) ---
        Log("Waiting for players to spawn...");
        yield return new UnityEngine.WaitForSecondsRealtime(3f);
        bool playersSpawned = false;
        for (int i = 0; i < 30; i++) {
            int pCount = CountSpawnedPlayers();
            if (pCount >= 2) {
                playersSpawned = true;
                Log($"Players spawned: {pCount}");
                break;
            }
            if (i % 5 == 0) Log($"Waiting for players... count={pCount}");
            yield return new UnityEngine.WaitForSecondsRealtime(1f);
        }
        if (!playersSpawned) {
            string failure = $"STUCK: players never spawned after 30s ({DescribeSpawnState()})";
            Log(failure);
            yield return failure;
            yield break;
        }

        // --- 8. Skip dialogue (wait for it to start, then Space) ---
        for (int w = 0; w < 20; w++) {
            var dm = UnityEngine.Object.FindFirstObjectByType<ZombieCrisis.Dialogue.DialogueManager>();
            if (dm != null && dm.IsPlaying) break;
            yield return new UnityEngine.WaitForSecondsRealtime(0.5f);
        }
        for (int i = 0; i < 30; i++) {
            var dm = UnityEngine.Object.FindFirstObjectByType<ZombieCrisis.Dialogue.DialogueManager>();
            if (dm == null || !dm.IsPlaying) break;
            Press(UnityEngine.InputSystem.Key.Space);
            yield return new UnityEngine.WaitForSecondsRealtime(0.15f);
            Release(UnityEngine.InputSystem.Key.Space);
            yield return new UnityEngine.WaitForSecondsRealtime(0.5f);
        }
        Log("Dialogue skipped");

        // --- 9. Teleport to UploadDevice ---
        yield return new UnityEngine.WaitForSecondsRealtime(1f);
        var ud = UnityEngine.GameObject.Find("UploadDevice");
        if (ud == null) { Log("ERROR: UploadDevice not found"); yield return "ERROR: UploadDevice not found"; yield break; }
        var target = ud.transform.position + new UnityEngine.Vector3(0f, 0.89f, 0f);
        foreach (var prefix in new[] { "Player_Player1", "Player_Player2" }) {
            foreach (var go in UnityEngine.Object.FindObjectsByType<UnityEngine.GameObject>(UnityEngine.FindObjectsSortMode.None)) {
                if (go.name.StartsWith(prefix) && !go.name.Contains("StatusBar")) {
                    var cc = go.GetComponent<UnityEngine.CharacterController>();
                    if (cc != null) cc.enabled = false;
                    var offset = prefix.Contains("Player1") ? new UnityEngine.Vector3(-0.5f, 0, 0) : new UnityEngine.Vector3(0.5f, 0, 0);
                    go.transform.position = target + offset;
                    if (cc != null) cc.enabled = true;
                    Log($"Teleported {go.name} to {go.transform.position}");
                    break;
                }
            }
        }
        yield return new UnityEngine.WaitForSecondsRealtime(1f);

        // --- 10. Interact with UploadDevice (E + U) ---
        Press(UnityEngine.InputSystem.Key.E);
        yield return new UnityEngine.WaitForSecondsRealtime(0.2f);
        Release(UnityEngine.InputSystem.Key.E);
        yield return new UnityEngine.WaitForSecondsRealtime(0.5f);
        Press(UnityEngine.InputSystem.Key.U);
        yield return new UnityEngine.WaitForSecondsRealtime(0.2f);
        Release(UnityEngine.InputSystem.Key.U);
        Log("UploadDevice interaction done (E+U)");
        yield return new UnityEngine.WaitForSecondsRealtime(5f);

        // --- 11. Select level (U) ---
        Press(UnityEngine.InputSystem.Key.U);
        yield return new UnityEngine.WaitForSecondsRealtime(0.2f);
        Release(UnityEngine.InputSystem.Key.U);
        Log("Level selected (U)");

        // --- 12. Wait for game playing with spawned players ---
        for (int i = 0; i < 90; i++) {
            var gm = ZombieCrisis.Core.GameManager.Instance;
            if (gm != null && gm.CurrentState.ToString() == "Playing" && gm.Player1 != null && gm.Player2 != null) break;
            if (i % 10 == 0) {
                var st = gm != null ? gm.CurrentState.ToString() : "no GM";
                Log($"Waiting for Playing... state={st} scene={UnityEngine.SceneManagement.SceneManager.GetActiveScene().name}");
            }
            yield return new UnityEngine.WaitForSecondsRealtime(1f);
        }
        var gmFinal = ZombieCrisis.Core.GameManager.Instance;
        string finalState = gmFinal != null ? gmFinal.CurrentState.ToString() : "no GM";
        string finalPlayer1 = gmFinal != null && gmFinal.Player1 != null ? gmFinal.Player1.name : "null";
        string finalPlayer2 = gmFinal != null && gmFinal.Player2 != null ? gmFinal.Player2.name : "null";
        Log($"Game state: {finalState}, P1: {finalPlayer1}, P2: {finalPlayer2}");
        if (gmFinal == null || gmFinal.CurrentState.ToString() != "Playing" || gmFinal.Player1 == null || gmFinal.Player2 == null) {
            string failure = $"STUCK: game never reached Playing with both players ({DescribeSpawnState()})";
            Log(failure);
            yield return failure;
            yield break;
        }
        yield return new UnityEngine.WaitForSecondsRealtime(2f);

        // --- 13. Test input ---
        // Find players
        UnityEngine.GameObject p1 = FindSpawnedPlayer("Player_Player1");
        UnityEngine.GameObject p2 = FindSpawnedPlayer("Player_Player2");
        if (p1 != null) sb.AppendLine($"P1 before: {p1.transform.position}");
        if (p2 != null) sb.AppendLine($"P2 before: {p2.transform.position}");

        // P1: WASD
        foreach (var k in new[] { UnityEngine.InputSystem.Key.W, UnityEngine.InputSystem.Key.A, UnityEngine.InputSystem.Key.S, UnityEngine.InputSystem.Key.D }) {
            Press(k); yield return new UnityEngine.WaitForSecondsRealtime(0.3f);
            Release(k); yield return null;
        }
        if (p1 != null) sb.AppendLine($"P1 after WASD: {p1.transform.position}");

        // P2: IJKL
        foreach (var k in new[] { UnityEngine.InputSystem.Key.I, UnityEngine.InputSystem.Key.J, UnityEngine.InputSystem.Key.K, UnityEngine.InputSystem.Key.L }) {
            Press(k); yield return new UnityEngine.WaitForSecondsRealtime(0.3f);
            Release(k); yield return null;
        }
        if (p2 != null) sb.AppendLine($"P2 after IJKL: {p2.transform.position}");

        // P1: 1234, P2: 6789
        foreach (var k in new[] { UnityEngine.InputSystem.Key.Digit1, UnityEngine.InputSystem.Key.Digit2, UnityEngine.InputSystem.Key.Digit3, UnityEngine.InputSystem.Key.Digit4 }) {
            Press(k); yield return new UnityEngine.WaitForSecondsRealtime(0.2f);
            Release(k); yield return new UnityEngine.WaitForSecondsRealtime(0.15f);
        }
        foreach (var k in new[] { UnityEngine.InputSystem.Key.Digit6, UnityEngine.InputSystem.Key.Digit7, UnityEngine.InputSystem.Key.Digit8, UnityEngine.InputSystem.Key.Digit9 }) {
            Press(k); yield return new UnityEngine.WaitForSecondsRealtime(0.2f);
            Release(k); yield return new UnityEngine.WaitForSecondsRealtime(0.15f);
        }
        sb.AppendLine("Building select done (1234/6789)");

        // F + H place
        Press(UnityEngine.InputSystem.Key.F);
        yield return new UnityEngine.WaitForSecondsRealtime(0.15f);
        Release(UnityEngine.InputSystem.Key.F);
        yield return new UnityEngine.WaitForSecondsRealtime(0.2f);
        Press(UnityEngine.InputSystem.Key.H);
        yield return new UnityEngine.WaitForSecondsRealtime(0.15f);
        Release(UnityEngine.InputSystem.Key.H);
        sb.AppendLine("F+H place done");

        if (p1 != null) sb.AppendLine($"P1 final: {p1.transform.position}");
        if (p2 != null) sb.AppendLine($"P2 final: {p2.transform.position}");
        sb.AppendLine($"Final scene: {UnityEngine.SceneManagement.SceneManager.GetActiveScene().name}");

        Log("AutoPlay complete!");
        yield return sb.ToString();
    }
}
