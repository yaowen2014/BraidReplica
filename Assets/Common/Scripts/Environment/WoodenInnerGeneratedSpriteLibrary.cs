using UnityEngine;

/// <summary>
/// Owns the generated Sprite sub-assets for exactly one WoodenInner authoring target. Keeping the
/// owner identifier on the asset prevents a prefab instance from ever clearing another instance's
/// generated Sprite references.
/// </summary>
public sealed class WoodenInnerGeneratedSpriteLibrary : ScriptableObject
{
    [SerializeField, HideInInspector] private string ownerId;

    public bool IsOwnedBy(string expectedOwnerId)
    {
        return !string.IsNullOrWhiteSpace(expectedOwnerId) && ownerId == expectedOwnerId;
    }

#if UNITY_EDITOR
    public void SetOwnerId(string value)
    {
        ownerId = value;
    }
#endif
}
