using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

[ExecuteAlways]
[DisallowMultipleComponent]
public sealed class CannonFuseController : MonoBehaviour
{
    private const string DefaultFuseAnchorPath = "Barrel/FuseAnchor";
    private const string PreviewObjectName = "__EditorFusePreview";
    private const float PreviewProgress = 0f;

#if UNITY_EDITOR
    private static bool cleanedLegacyHiddenPreviewInstances;

    [InitializeOnLoadMethod]
    private static void InitializeLegacyHiddenPreviewCleanup()
    {
        cleanedLegacyHiddenPreviewInstances = false;
        EditorApplication.delayCall -= CleanupLegacyHiddenPreviewInstances;
        EditorApplication.delayCall += CleanupLegacyHiddenPreviewInstances;
    }
#endif

    [SerializeField] private FuseBurnEffect fuseEffectPrefab;
    [SerializeField] private Transform fuseAnchor;

    private FuseBurnEffect fuseEffectInstance;
    private FuseBurnEffect effectSourcePrefab;
    private bool isPreviewInstance;
    private bool previewDirty;

    private void Awake()
    {
        TryAutoAssignReferences();
        if (Application.isPlaying)
        {
            RefreshEffectState();
            return;
        }

        MarkPreviewDirty();
    }

    private void OnEnable()
    {
        TryAutoAssignReferences();
        if (Application.isPlaying)
        {
            RefreshEffectState();
            return;
        }

        MarkPreviewDirty();
    }

    private void OnDisable()
    {
        if (Application.isPlaying)
        {
            HideFuseImmediate();
            return;
        }

        DestroyEffectInstanceImmediate();
    }

    private void OnValidate()
    {
        TryAutoAssignReferences();
        MarkPreviewDirty();
    }

    private void LateUpdate()
    {
        if (Application.isPlaying)
        {
            return;
        }

        if (!previewDirty)
        {
            return;
        }

        RefreshEffectState();
    }

    private void OnTransformParentChanged()
    {
        if (Application.isPlaying)
        {
            return;
        }

        MarkPreviewDirty();
    }

    public void SetFuseProgress(float progress)
    {
        if (!TryGetEffectInstance(out var effectInstance))
        {
            return;
        }

        SyncEffectTransform(effectInstance.transform);
        if (!effectInstance.gameObject.activeSelf)
        {
            effectInstance.gameObject.SetActive(true);
        }

        effectInstance.SetProgress(progress);
    }

    public void HideFuseImmediate()
    {
        if (!TryGetExistingEffectInstance(out var effectInstance))
        {
            return;
        }

        effectInstance.ResetBurn();
        if (effectInstance.gameObject.activeSelf)
        {
            effectInstance.gameObject.SetActive(false);
        }
    }

    private bool TryGetEffectInstance(out FuseBurnEffect effectInstance)
    {
        if (TryGetExistingEffectInstance(out effectInstance))
        {
            if (Application.isPlaying && isPreviewInstance)
            {
                DestroyEffectInstanceImmediate();
                effectInstance = null;
            }
            else
            {
                return true;
            }
        }

        if (fuseEffectPrefab == null || fuseAnchor == null)
        {
            effectInstance = null;
            return false;
        }

        fuseEffectInstance = Instantiate(fuseEffectPrefab, fuseAnchor);
        fuseEffectInstance.name = fuseEffectPrefab.name;
        effectInstance = fuseEffectInstance;
        effectSourcePrefab = fuseEffectPrefab;
        isPreviewInstance = !Application.isPlaying;
        SyncEffectTransform(effectInstance.transform);

        if (isPreviewInstance)
        {
            ConfigureEditorPreview(effectInstance);
        }
        else
        {
            effectInstance.ResetBurn();
            effectInstance.gameObject.SetActive(false);
        }

        return true;
    }

    private void SyncEffectTransform(Transform effectTransform)
    {
        if (effectTransform == null)
        {
            return;
        }

        if (fuseAnchor != null && effectTransform.parent != fuseAnchor)
        {
            effectTransform.SetParent(fuseAnchor, false);
        }

        effectTransform.localPosition = Vector3.zero;
        effectTransform.localRotation = Quaternion.identity;
        effectTransform.localScale = GetScaleCompensation(fuseAnchor);
    }

    private static Vector3 GetScaleCompensation(Transform parentTransform)
    {
        if (parentTransform == null)
        {
            return Vector3.one;
        }

        var parentLossyScale = parentTransform.lossyScale;
        return new Vector3(
            GetAxisScaleCompensation(parentLossyScale.x),
            GetAxisScaleCompensation(parentLossyScale.y),
            GetAxisScaleCompensation(parentLossyScale.z));
    }

    private static float GetAxisScaleCompensation(float axisScale)
    {
        if (Mathf.Abs(axisScale) <= Mathf.Epsilon)
        {
            return 1f;
        }

        return axisScale < 0f ? -1f : 1f;
    }

    private void TryAutoAssignReferences()
    {
        if (fuseAnchor == null)
        {
            var foundAnchor = transform.Find(DefaultFuseAnchorPath);
            if (foundAnchor != null)
            {
                fuseAnchor = foundAnchor;
            }
        }
    }

    private void RefreshEffectState()
    {
        previewDirty = false;

        if (Application.isPlaying)
        {
            if (isPreviewInstance)
            {
                DestroyEffectInstanceImmediate();
            }

            return;
        }

#if UNITY_EDITOR
        CleanupLegacyHiddenPreviewInstances();
#endif

        if (!IsEditorPreviewContextValid())
        {
            DestroyEffectInstanceImmediate();
            return;
        }

        if (fuseEffectPrefab == null || fuseAnchor == null)
        {
            DestroyEffectInstanceImmediate();
            return;
        }

        if (fuseEffectInstance != null &&
            (!isPreviewInstance ||
            effectSourcePrefab != fuseEffectPrefab ||
            fuseEffectInstance.transform.parent != fuseAnchor))
        {
            DestroyEffectInstanceImmediate();
        }

        if (!TryGetEffectInstance(out var effectInstance))
        {
            return;
        }

        ConfigureEditorPreview(effectInstance);
    }

    private void ConfigureEditorPreview(FuseBurnEffect effectInstance)
    {
        if (effectInstance == null)
        {
            return;
        }

        isPreviewInstance = true;
        effectSourcePrefab = fuseEffectPrefab;
        effectInstance.name = PreviewObjectName;
        SyncEffectTransform(effectInstance.transform);
        ApplyEditorPreviewFlags(effectInstance.gameObject);
        if (!effectInstance.gameObject.activeSelf)
        {
            effectInstance.gameObject.SetActive(true);
        }

        effectInstance.SetProgress(PreviewProgress);
    }

    private void MarkPreviewDirty()
    {
        previewDirty = true;
    }

    private void DestroyEffectInstanceImmediate()
    {
        if (fuseEffectInstance == null)
        {
            effectSourcePrefab = null;
            isPreviewInstance = false;
            return;
        }

        if (Application.isPlaying)
        {
            Destroy(fuseEffectInstance.gameObject);
        }
        else
        {
            DestroyImmediate(fuseEffectInstance.gameObject);
        }

        fuseEffectInstance = null;
        effectSourcePrefab = null;
        isPreviewInstance = false;
    }

    private static void ApplyEditorPreviewFlags(GameObject root)
    {
        if (root == null || Application.isPlaying)
        {
            return;
        }

        ApplyHideFlagsRecursively(root.transform, HideFlags.DontSaveInEditor);
    }

    private static void ApplyHideFlagsRecursively(Transform current, HideFlags hideFlags)
    {
        if (current == null)
        {
            return;
        }

        current.gameObject.hideFlags = hideFlags;
        var components = current.GetComponents<Component>();
        for (var i = 0; i < components.Length; i++)
        {
            if (components[i] == null)
            {
                continue;
            }

            components[i].hideFlags = hideFlags;
        }

        for (var i = 0; i < current.childCount; i++)
        {
            ApplyHideFlagsRecursively(current.GetChild(i), hideFlags);
        }
    }

    private bool IsEditorPreviewContextValid()
    {
#if UNITY_EDITOR
        if (EditorUtility.IsPersistent(this) || EditorUtility.IsPersistent(gameObject))
        {
            return false;
        }
#endif

        return gameObject.scene.IsValid() && gameObject.scene.isLoaded;
    }

    private bool TryGetExistingEffectInstance(out FuseBurnEffect effectInstance)
    {
        if (fuseEffectInstance == null && !Application.isPlaying)
        {
            fuseEffectInstance = FindOwnedPreviewEffectInstance();
            if (fuseEffectInstance != null)
            {
                effectSourcePrefab = fuseEffectPrefab;
                isPreviewInstance = true;
            }
        }

        if (fuseEffectInstance == null)
        {
            effectInstance = null;
            return false;
        }

        effectInstance = fuseEffectInstance;
        return true;
    }

    private FuseBurnEffect FindOwnedPreviewEffectInstance()
    {
        if (fuseAnchor == null)
        {
            return null;
        }

        for (var i = 0; i < fuseAnchor.childCount; i++)
        {
            var child = fuseAnchor.GetChild(i);
            if (child == null || child.name != PreviewObjectName)
            {
                continue;
            }

            var effectInstance = child.GetComponent<FuseBurnEffect>();
            if (effectInstance != null)
            {
                return effectInstance;
            }
        }

        return null;
    }

#if UNITY_EDITOR
    private static void CleanupLegacyHiddenPreviewInstances()
    {
        if (cleanedLegacyHiddenPreviewInstances)
        {
            return;
        }

        cleanedLegacyHiddenPreviewInstances = true;
        var previewEffects = Resources.FindObjectsOfTypeAll<FuseBurnEffect>();
        for (var i = 0; i < previewEffects.Length; i++)
        {
            var effect = previewEffects[i];
            if (effect == null)
            {
                continue;
            }

            var root = effect.gameObject;
            if ((root.hideFlags & HideFlags.HideAndDontSave) != HideFlags.HideAndDontSave)
            {
                continue;
            }

            DestroyImmediate(root);
        }
    }
#endif
}
