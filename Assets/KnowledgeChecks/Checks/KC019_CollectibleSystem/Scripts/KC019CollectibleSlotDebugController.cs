using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

public sealed class KC019CollectibleSlotDebugController : MonoBehaviour
{
    private const Key SlotOneKey = Key.Digit1;
    private const Key SlotTwoKey = Key.Digit2;
    private const Key ReloadSceneKey = Key.R;
    private const Key ClearSlotKey = Key.Backspace;

    [SerializeField] private string slotOneName = CollectibleSaveSlotContext.DefaultSlotName;
    [SerializeField] private string slotTwoName = "slot_02";

    private void Start()
    {
        LogStatus("Initialized");
    }

    private void Update()
    {
        var keyboard = Keyboard.current;
        if (keyboard == null)
        {
            return;
        }

        if (keyboard[SlotOneKey].wasPressedThisFrame)
        {
            SetSlot(slotOneName);
        }

        if (keyboard[SlotTwoKey].wasPressedThisFrame)
        {
            SetSlot(slotTwoName);
        }

        if (keyboard[ReloadSceneKey].wasPressedThisFrame)
        {
            ReloadScene();
        }

        if (keyboard[ClearSlotKey].wasPressedThisFrame)
        {
            ClearCurrentSlot();
        }
    }

    private void OnGUI()
    {
        var scenePath = SceneManager.GetActiveScene().path;
        var totalCount = CollectibleRegistry.GetTotalCount(scenePath);
        var collectedCount = CollectibleStateRepository.GetCollectedCount(scenePath);

        GUI.Label(new Rect(12f, 12f, 560f, 22f), $"KC019 Slot: {CollectibleSaveSlotContext.CurrentSlotName}");
        GUI.Label(new Rect(12f, 34f, 560f, 22f), $"KC019 Progress: {collectedCount} / {totalCount}");
        GUI.Label(new Rect(12f, 56f, 900f, 22f), "Controls: [1] slot_01  [2] slot_02  [R] reload scene  [Backspace] clear current slot");
    }

    private void SetSlot(string slotName)
    {
        CollectibleSaveSlotContext.SetCurrentSlot(slotName);
        LogStatus($"Switched to slot '{CollectibleSaveSlotContext.CurrentSlotName}'");
    }

    private void ReloadScene()
    {
        SceneManager.LoadScene(SceneManager.GetActiveScene().path, LoadSceneMode.Single);
    }

    private void ClearCurrentSlot()
    {
        var currentSlotName = CollectibleSaveSlotContext.CurrentSlotName;
        if (!CollectibleStateRepository.DeleteSlotData(currentSlotName))
        {
            return;
        }

        CollectibleSaveSlotContext.RefreshCurrentSlot();
        LogStatus($"Cleared slot '{currentSlotName}'");
    }

    private static void LogStatus(string message)
    {
        Debug.Log(
            $"[KC019CollectibleSlotDebugController] {message}. " +
            $"Current slot='{CollectibleSaveSlotContext.CurrentSlotName}', file='{CollectibleStateRepository.GetCurrentSlotFilePath()}'.");
    }
}
