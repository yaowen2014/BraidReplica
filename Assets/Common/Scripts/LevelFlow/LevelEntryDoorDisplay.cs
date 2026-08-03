using System;
using UnityEngine;

public enum LevelEntryDoorSkin
{
    Skin1,
    Skin2,
    Skin3
}

[DisallowMultipleComponent]
[RequireComponent(typeof(LevelDoor))]
public sealed class LevelEntryDoorDisplay : MonoBehaviour
{
    [Serializable]
    private struct SkinSprites
    {
        public Sprite Door;
        public Sprite Top;
    }

    [SerializeField] private LevelDoor levelDoor;
    [SerializeField] private SpriteRenderer doorRenderer;
    [SerializeField] private SpriteRenderer topRenderer;
    [SerializeField] private SpriteRenderer iconRenderer;
    [SerializeField] private TextMesh remainingFragmentCount;
    [Header("Level Icon Crop")]
    [Tooltip("Center crop size in source-sprite pixels. The cropped icon keeps the current on-screen size.")]
    [SerializeField] private Vector2Int iconCropSizePixels = new(112, 112);
    [SerializeField] private LevelEntryDoorSkin skin;
    [SerializeField] private SkinSprites[] skins = new SkinSprites[3];

    private Sprite croppedIcon;
    private Sprite croppedIconSource;
    private Vector2Int croppedIconSizePixels;
    private Vector3 iconBaseLocalScale;
    private bool hasIconBaseLocalScale;

    private void Awake()
    {
        ResolveReferences();
        CaptureIconBaseLocalScale();
        ApplySkin();
        RefreshDisplay();
    }

    private void OnEnable()
    {
        FragmentStateRepository.FragmentStateChanged += HandleFragmentStateChanged;
        FragmentStateRepository.SlotRefreshed += HandleSlotRefreshed;
        RefreshDisplay();
    }

    private void OnDisable()
    {
        FragmentStateRepository.FragmentStateChanged -= HandleFragmentStateChanged;
        FragmentStateRepository.SlotRefreshed -= HandleSlotRefreshed;
    }

    private void OnValidate()
    {
        ResolveReferences();
        CaptureIconBaseLocalScale();
        ApplySkin();
        ReleaseCroppedIcon();
        if (Application.isPlaying)
        {
            RefreshDisplay();
        }
    }

    private void OnDestroy()
    {
        ReleaseCroppedIcon();
    }

    private void ResolveReferences()
    {
        if (levelDoor == null)
        {
            levelDoor = GetComponent<LevelDoor>();
        }

        if (doorRenderer == null)
        {
            doorRenderer = GetComponent<SpriteRenderer>();
        }
    }

    private void ApplySkin()
    {
        var skinIndex = (int)skin;
        if (skinIndex < 0 || skins == null || skinIndex >= skins.Length)
        {
            return;
        }

        var selectedSkin = skins[skinIndex];
        if (doorRenderer != null && selectedSkin.Door != null)
        {
            doorRenderer.sprite = selectedSkin.Door;
        }

        if (topRenderer != null && selectedSkin.Top != null)
        {
            topRenderer.sprite = selectedSkin.Top;
        }
    }

    private void RefreshDisplay()
    {
        var mapId = levelDoor?.TargetMapId?.Trim() ?? string.Empty;
        RefreshLevelIcon(mapId);
        RefreshRemainingFragmentCount(mapId);
    }

    private void RefreshLevelIcon(string mapId)
    {
        if (iconRenderer == null)
        {
            return;
        }

        var catalog = SceneFlowCatalog.LoadDefault();
        Sprite icon = null;
        if (!string.IsNullOrEmpty(mapId) && catalog != null && catalog.TryGetMap(mapId, out var level))
        {
            icon = level.Icon;
        }

        var displayIcon = GetDisplayIcon(icon);
        iconRenderer.sprite = displayIcon;
        iconRenderer.enabled = displayIcon != null;
    }

    private Sprite GetDisplayIcon(Sprite sourceIcon)
    {
        if (sourceIcon == null)
        {
            ReleaseCroppedIcon();
            return null;
        }

        CaptureIconBaseLocalScale();
        var sourceRect = sourceIcon.textureRect;
        var sourceWidth = Mathf.FloorToInt(sourceRect.width);
        var sourceHeight = Mathf.FloorToInt(sourceRect.height);
        if (sourceWidth <= 0 || sourceHeight <= 0)
        {
            ReleaseCroppedIcon();
            return sourceIcon;
        }

        var cropWidth = Mathf.Clamp(iconCropSizePixels.x, 1, sourceWidth);
        var cropHeight = Mathf.Clamp(iconCropSizePixels.y, 1, sourceHeight);
        var cropSize = new Vector2Int(cropWidth, cropHeight);
        if (cropWidth == sourceWidth && cropHeight == sourceHeight)
        {
            ReleaseCroppedIcon();
            return sourceIcon;
        }

        if (croppedIcon != null && croppedIconSource == sourceIcon && croppedIconSizePixels == cropSize)
        {
            ApplyCroppedIconScale(sourceRect, cropSize);
            return croppedIcon;
        }

        ReleaseCroppedIcon();
        var cropRect = new Rect(
            sourceRect.x + (sourceRect.width - cropWidth) * 0.5f,
            sourceRect.y + (sourceRect.height - cropHeight) * 0.5f,
            cropWidth,
            cropHeight);
        croppedIcon = Sprite.Create(
            sourceIcon.texture,
            cropRect,
            new Vector2(0.5f, 0.5f),
            sourceIcon.pixelsPerUnit,
            0,
            SpriteMeshType.FullRect);
        croppedIcon.name = $"{sourceIcon.name}-Crop-{cropWidth}x{cropHeight}";
        croppedIconSource = sourceIcon;
        croppedIconSizePixels = cropSize;
        ApplyCroppedIconScale(sourceRect, cropSize);
        return croppedIcon;
    }

    private void CaptureIconBaseLocalScale()
    {
        if (iconRenderer != null && !hasIconBaseLocalScale)
        {
            iconBaseLocalScale = iconRenderer.transform.localScale;
            hasIconBaseLocalScale = true;
        }
    }

    private void ApplyCroppedIconScale(Rect sourceRect, Vector2Int cropSize)
    {
        if (iconRenderer == null || !hasIconBaseLocalScale)
        {
            return;
        }

        iconRenderer.transform.localScale = new Vector3(
            iconBaseLocalScale.x * sourceRect.width / cropSize.x,
            iconBaseLocalScale.y * sourceRect.height / cropSize.y,
            iconBaseLocalScale.z);
    }

    private void ReleaseCroppedIcon()
    {
        if (croppedIcon != null)
        {
            if (Application.isPlaying)
            {
                Destroy(croppedIcon);
            }
            else
            {
                DestroyImmediate(croppedIcon);
            }
        }

        croppedIcon = null;
        croppedIconSource = null;
        croppedIconSizePixels = default;
        if (iconRenderer != null && hasIconBaseLocalScale)
        {
            iconRenderer.transform.localScale = iconBaseLocalScale;
        }
    }

    private void RefreshRemainingFragmentCount(string mapId)
    {
        if (remainingFragmentCount == null)
        {
            return;
        }

        var progress = string.IsNullOrEmpty(mapId)
            ? new FragmentProgress(0, 0)
            : FragmentStateRepository.GetProgress(mapId: mapId);
        var remainingCount = Mathf.Max(0, progress.TotalCount - progress.CollectedCount);
        var shouldShowCount = remainingCount > 0;

        remainingFragmentCount.text = remainingCount.ToString();
        if (remainingFragmentCount.gameObject.activeSelf != shouldShowCount)
        {
            remainingFragmentCount.gameObject.SetActive(shouldShowCount);
        }
    }

    private void HandleFragmentStateChanged(FragmentStateChange _)
    {
        RefreshDisplay();
    }

    private void HandleSlotRefreshed(string _)
    {
        RefreshDisplay();
    }
}
