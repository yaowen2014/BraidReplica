using UnityEngine;

[DisallowMultipleComponent]
public sealed class ForceIndicator2D : MonoBehaviour
{
    [SerializeField] private Transform forcePoint;
    [SerializeField] private Transform indicatorRoot;
    [SerializeField] private TextMesh forceLabel;
    [SerializeField, Min(0f)] private float arrowHeight = 1.1f;
    [SerializeField, Min(0f)] private float labelHeight = 1.9f;

    private void LateUpdate()
    {
        if (forcePoint == null)
        {
            return;
        }

        if (indicatorRoot != null)
        {
            indicatorRoot.position = forcePoint.position;
            indicatorRoot.rotation = Quaternion.identity;
        }

        if (forceLabel != null)
        {
            forceLabel.transform.position = forcePoint.position + Vector3.up * labelHeight;
        }
    }
}
