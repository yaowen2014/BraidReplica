using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

[DisallowMultipleComponent]
[RequireComponent(typeof(Collider2D))]
public sealed class LevelDoor : MonoBehaviour
{
    private const Key EnterDoorKey = Key.W;

    [SerializeField] private string targetLevel;
    [SerializeField] private string targetSpawnPointId;

    private Collider2D triggerCollider;
    private PlayerController overlappingPlayer;
    private bool isLoadingScene;

    public string TargetLevel => targetLevel;
    public string TargetSpawnPointId => targetSpawnPointId;

    private void Awake()
    {
        triggerCollider = GetComponent<Collider2D>();
        if (triggerCollider != null)
        {
            triggerCollider.isTrigger = true;
        }
    }

    private void Update()
    {
        if (isLoadingScene || overlappingPlayer == null)
        {
            return;
        }

        var manager = TimeRewindManager.Instance;
        if (manager != null && manager.IsTimeControlActive)
        {
            return;
        }

        var keyboard = Keyboard.current;
        if (keyboard?[EnterDoorKey]?.wasPressedThisFrame ?? false)
        {
            TryEnterDoor();
        }
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        var player = other.GetComponent<PlayerController>();
        if (player != null)
        {
            overlappingPlayer = player;
        }
    }

    private void OnTriggerExit2D(Collider2D other)
    {
        if (overlappingPlayer == null)
        {
            return;
        }

        var player = other.GetComponent<PlayerController>();
        if (player == overlappingPlayer)
        {
            overlappingPlayer = null;
        }
    }

    private void OnDisable()
    {
        overlappingPlayer = null;
        isLoadingScene = false;
    }

    private void Reset()
    {
        var collider2D = GetComponent<Collider2D>();
        if (collider2D != null)
        {
            collider2D.isTrigger = true;
        }
    }

    private void OnValidate()
    {
        targetLevel = targetLevel?.Trim();
        targetSpawnPointId = targetSpawnPointId?.Trim();
    }

    private void TryEnterDoor()
    {
        if (overlappingPlayer == null)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(targetLevel))
        {
            Debug.LogError($"[LevelDoor] Door '{name}' is missing targetLevel and cannot trigger a scene transition.");
            return;
        }

        var buildIndex = SceneUtility.GetBuildIndexByScenePath(targetLevel);
        if (buildIndex < 0)
        {
            Debug.LogError(
                $"[LevelDoor] Door '{name}' targets scene '{targetLevel}', but it is not present in Build Settings.");
            return;
        }

        isLoadingScene = true;
        LevelTransitionContext.SetDoorEntry(targetLevel, targetSpawnPointId, name);
        SceneManager.LoadScene(targetLevel, LoadSceneMode.Single);
    }
}
