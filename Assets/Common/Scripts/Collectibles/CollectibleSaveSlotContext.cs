using System;

public static class CollectibleSaveSlotContext
{
    public const string DefaultSlotName = "slot_01";

    private static string currentSlotName = DefaultSlotName;

    public static event Action<string> SlotChanged;

    public static string CurrentSlotName => NormalizeSlotName(currentSlotName);

    public static void SetCurrentSlot(string slotName)
    {
        var normalizedSlotName = NormalizeSlotName(slotName);
        if (string.Equals(CurrentSlotName, normalizedSlotName, StringComparison.Ordinal))
        {
            return;
        }

        currentSlotName = normalizedSlotName;
        CollectibleStateRepository.ResetCache();
        SlotChanged?.Invoke(currentSlotName);
    }

    public static void RefreshCurrentSlot()
    {
        currentSlotName = NormalizeSlotName(currentSlotName);
        CollectibleStateRepository.ResetCache();
        SlotChanged?.Invoke(currentSlotName);
    }

    public static string NormalizeSlotName(string slotName)
    {
        var trimmedSlotName = slotName?.Trim();
        if (string.IsNullOrWhiteSpace(trimmedSlotName))
        {
            return DefaultSlotName;
        }

        var invalidCharacters = System.IO.Path.GetInvalidFileNameChars();
        var sanitizedCharacters = trimmedSlotName.ToCharArray();
        for (var i = 0; i < sanitizedCharacters.Length; i++)
        {
            for (var j = 0; j < invalidCharacters.Length; j++)
            {
                if (sanitizedCharacters[i] != invalidCharacters[j])
                {
                    continue;
                }

                sanitizedCharacters[i] = '_';
                break;
            }
        }

        return new string(sanitizedCharacters);
    }
}
