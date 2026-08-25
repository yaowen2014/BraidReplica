using UnityEngine;

/// <summary>
/// Editor-authored wooden-platform interior. Generated fragments are deliberately persisted as
/// sprite sub-assets so the selected random slices remain stable until this component is regenerated.
/// </summary>
[DisallowMultipleComponent]
public sealed class WoodenInner : MonoBehaviour
{
    public const float PixelsPerUnit = 80f;

    [Header("Target Rectangle (Pixels)")]
    [SerializeField, Min(1)] private int widthPixels = 480;
    [SerializeField, Min(1)] private int heightPixels = 80;

    [Header("Fragment")]
    [SerializeField, Min(1)] private int fragmentWidthPixels = 80;
    [SerializeField] private Color fragmentColor = Color.white;

    [Header("Horizontal Overlap (Pixels)")]
    [SerializeField, Min(0)] private int minimumHorizontalOverlapPixels = 1;
    [SerializeField, Min(0)] private int maximumHorizontalOverlapPixels = 3;

    [SerializeField] private Transform generatedFragmentsRoot;
    [SerializeField, HideInInspector] private WoodenInnerGeneratedSpriteLibrary generatedSpriteLibrary;
    [SerializeField, HideInInspector] private int lastGenerationSeed;

    public int WidthPixels => widthPixels;
    public int HeightPixels => heightPixels;
    public int FragmentWidthPixels => fragmentWidthPixels;
    public Color FragmentColor => fragmentColor;
    public int MinimumHorizontalOverlapPixels => minimumHorizontalOverlapPixels;
    public int MaximumHorizontalOverlapPixels => maximumHorizontalOverlapPixels;
    public Transform GeneratedFragmentsRoot => generatedFragmentsRoot;
    public WoodenInnerGeneratedSpriteLibrary GeneratedSpriteLibrary => generatedSpriteLibrary;
    public int LastGenerationSeed => lastGenerationSeed;

    private void Reset()
    {
#if UNITY_EDITOR
        EnsureGeneratedFragmentsRoot();
#endif
    }

    private void OnValidate()
    {
        widthPixels = Mathf.Max(1, widthPixels);
        heightPixels = Mathf.Max(1, heightPixels);
        fragmentWidthPixels = Mathf.Max(1, fragmentWidthPixels);

        minimumHorizontalOverlapPixels = Mathf.Max(0, minimumHorizontalOverlapPixels);
        maximumHorizontalOverlapPixels = Mathf.Max(0, maximumHorizontalOverlapPixels);
    }

#if UNITY_EDITOR
    public Transform EnsureGeneratedFragmentsRoot()
    {
        if (generatedFragmentsRoot != null)
        {
            return generatedFragmentsRoot;
        }

        var existing = transform.Find("GeneratedFragments");
        if (existing != null)
        {
            generatedFragmentsRoot = existing;
            return generatedFragmentsRoot;
        }

        var root = new GameObject("GeneratedFragments");
        root.transform.SetParent(transform, false);
        generatedFragmentsRoot = root.transform;
        return generatedFragmentsRoot;
    }

    public void SetLastGenerationSeed(int seed)
    {
        lastGenerationSeed = seed;
    }

    public void SetGeneratedSpriteLibrary(WoodenInnerGeneratedSpriteLibrary library)
    {
        generatedSpriteLibrary = library;
    }
#endif
}
