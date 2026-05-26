// Check if Laboratory scene is loaded and ready
var scenes = new List<string>();
for (int i = 0; i < SceneManager.sceneCount; i++)
    scenes.Add(SceneManager.GetSceneAt(i).name);
var active = SceneManager.GetActiveScene().name;
var gm = ZombieCrisis.Core.GameManager.Instance;
var gmState = gm != null ? gm.CurrentState.ToString() : "null";
$"active={active}, loaded=[{string.Join(",", scenes)}], gmState={gmState}"
