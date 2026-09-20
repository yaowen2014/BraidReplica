using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Keeps the fence authoring previews in sync with the scene view.
///
/// The generator components themselves must not rebuild from Awake/OnEnable/OnValidate
/// (<c>ProceduralEnvironmentLifecycleTests</c> asserts that a clean prefab is left untouched), so
/// the edit-mode refresh lives here in the editor assembly. It only ever triggers the components'
/// non-persistent preview path: no serialized value is written, so opening a scene stays clean.
/// </summary>
[InitializeOnLoad]
public static class FenceAuthoringPreviewRefresh
{
    static FenceAuthoringPreviewRefresh()
    {
        EditorSceneManager.sceneOpened += (_, _) => RefreshLoadedScenes();
        // Editor start / domain reload with a scene already open does not necessarily raise
        // sceneOpened, so refresh once on the first editor tick as well.
        EditorApplication.delayCall += () => RefreshLoadedScenes();
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.EnteredEditMode)
            {
                RefreshLoadedScenes();
            }
        };
    }

    [MenuItem("Tools/Fence/Refresh Authoring Previews")]
    public static void RefreshLoadedScenesFromMenu() => RefreshLoadedScenes(verbose: true);

    private static void RefreshLoadedScenes(bool verbose = false)
    {
        if (Application.isPlaying)
        {
            return;
        }

        var refreshed = 0;

        var wideFences = Object.FindObjectsByType<VariableWidthWideFence>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (var index = 0; index < wideFences.Length; index++)
        {
            var wideFence = wideFences[index];
            if (!IsEditableSceneObject(wideFence))
            {
                continue;
            }

            wideFence.RefreshAuthoringPreview();
            refreshed++;
        }

        var fences = Object.FindObjectsByType<VariableWidthFence>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (var index = 0; index < fences.Length; index++)
        {
            var fence = fences[index];
            if (!IsEditableSceneObject(fence) || fence.GetComponentInParent<VariableWidthWideFence>() != null)
            {
                // The wide fence already renders its tail preview at the size it wants; refreshing
                // the tail again here would override that with its own serialized values.
                continue;
            }

            fence.RefreshAuthoringPreview();
            refreshed++;
        }

        if (verbose)
        {
            Debug.Log($"[Fence] Refreshed authoring previews for {refreshed} fence component(s).");
        }
    }

    private static bool IsEditableSceneObject(Component component)
    {
        if (component == null)
        {
            return false;
        }

        var scene = component.gameObject.scene;
        // isSubScene covers prefab contents / prefab stage / preview scenes: those must never be
        // touched by the authoring refresh.
        return scene.IsValid() && scene.isLoaded && !scene.isSubScene;
    }
}
