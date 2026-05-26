// Ensure MainMenu scene is open (Edit Mode only)
var scene = SceneManager.GetActiveScene();
scene.name == "MainMenu"
    ? "MainMenu already open"
    : EditorSceneManager.OpenScene("Assets/_Project/Scenes/MainMenu.unity").name
