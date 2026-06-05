using UnityEngine;

[DisallowMultipleComponent]
public sealed class CannonFuseController : MonoBehaviour
{
    private const string DefaultFuseAnchorPath = "Barrel/FuseAnchor";

    [SerializeField] private FuseBurnEffect fuseEffectPrefab;
    [SerializeField] private Transform fuseAnchor;

    private FuseBurnEffect fuseEffectInstance;

    private void Awake()
    {
        TryAutoAssignReferences();
        HideFuseImmediate();
    }

    private void OnEnable()
    {
        TryAutoAssignReferences();
        HideFuseImmediate();
    }

    private void OnDisable()
    {
        HideFuseImmediate();
    }

    private void OnValidate()
    {
        TryAutoAssignReferences();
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
            return true;
        }

        if (fuseEffectPrefab == null || fuseAnchor == null || !Application.isPlaying)
        {
            return false;
        }

        fuseEffectInstance = Instantiate(fuseEffectPrefab, fuseAnchor);
        fuseEffectInstance.name = fuseEffectPrefab.name;
        effectInstance = fuseEffectInstance;
        SyncEffectTransform(effectInstance.transform);
        effectInstance.ResetBurn();
        effectInstance.gameObject.SetActive(false);
        return true;
    }

    private bool TryGetExistingEffectInstance(out FuseBurnEffect effectInstance)
    {
        if (fuseEffectInstance == null)
        {
            effectInstance = null;
            return false;
        }

        effectInstance = fuseEffectInstance;
        return true;
    }

    private void SyncEffectTransform(Transform effectTransform)
    {
        if (effectTransform == null)
        {
            return;
        }

        effectTransform.localPosition = Vector3.zero;
        effectTransform.localRotation = Quaternion.identity;
        effectTransform.localScale = Vector3.one;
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
}
