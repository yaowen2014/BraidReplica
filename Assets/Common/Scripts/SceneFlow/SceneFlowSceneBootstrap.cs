using UnityEngine;
using UnityEngine.SceneManagement;

[DefaultExecutionOrder(-900)]
[DisallowMultipleComponent]
public sealed class SceneFlowSceneBootstrap : MonoBehaviour
{
    private void Start()
    {
        LevelTransitionManager.NotifySceneBootstrapComplete(SceneManager.GetActiveScene());
    }
}
