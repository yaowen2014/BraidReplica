// Open GamePlay scene (Edit Mode)
var scene = SceneManager.GetActiveScene();
scene.name == "GamePlay"
    ? "GamePlay already open"
    : EditorSceneManager.OpenScene("Assets/_Project/Scenes/GamePlay.unity").name
