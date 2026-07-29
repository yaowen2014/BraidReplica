using UnityEngine;

public static class GameSaveService
{
    public static bool FlushCurrentSlot(out string error)
    {
        // Fragment data is persisted synchronously by FragmentStateRepository.
        error = string.Empty;
        return true;
    }

    public static bool DeleteAndCreateNewGame(out string error)
    {
        error = string.Empty;
        var slot = CollectibleSaveSlotContext.CurrentSlotName;
        if (!FragmentStateRepository.DeleteSlotData(slot))
        {
            error = "SAVE_DELETE_FAILED";
            return false;
        }

        CollectibleSaveSlotContext.RefreshCurrentSlot();
        FragmentStateRepository.GetProgress();
        Debug.Log($"[GameSaveService] Created a new empty save for slot '{slot}'.");
        return true;
    }
}
