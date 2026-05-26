// Check if game level is loaded and players are spawned
var scenes = new List<string>();
for (int i = 0; i < SceneManager.sceneCount; i++)
    scenes.Add(SceneManager.GetSceneAt(i).name);
var gm = ZombieCrisis.Core.GameManager.Instance;
var state = gm != null ? gm.CurrentState.ToString() : "null";
var p1 = gm?.Player1 != null ? gm.Player1.name : "null";
var p2 = gm?.Player2 != null ? gm.Player2.name : "null";
var lpm = ZombieCrisis.Core.LevelProgressManager.Instance;
var artLevel = lpm != null ? (lpm.CurrentArtLevelSceneName ?? "null") : "no_lpm";
var artLoading = lpm != null ? lpm.IsArtLevelLoading.ToString() : "no_lpm";
$"scenes=[{string.Join(",", scenes)}], state={state}, p1={p1}, p2={p2}, art={artLevel}, artLoading={artLoading}"
