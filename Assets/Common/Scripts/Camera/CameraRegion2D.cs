using UnityEngine;

[DisallowMultipleComponent]
public sealed class CameraRegion2D : MonoBehaviour
{
    [SerializeField] private string regionId = "Region";
    [SerializeField] private float leftBound = -10f;
    [SerializeField] private float rightBound = 10f;
    [SerializeField] private bool useVerticalBounds;
    [SerializeField] private float topBound = 5f;
    [SerializeField] private float bottomBound = -5f;
    [SerializeField] private int priority;
    [SerializeField] private CameraRegionTransitionRule enterFromLeftRule;
    [SerializeField] private CameraRegionTransitionRule enterFromRightRule;
    [SerializeField] private CameraRegionTransitionRule exitToLeftRule;
    [SerializeField] private CameraRegionTransitionRule exitToRightRule;
    [SerializeField] private CameraRegionTransitionRule enterFromBottomRule;
    [SerializeField] private CameraRegionTransitionRule enterFromTopRule;
    [SerializeField] private CameraRegionTransitionRule exitToBottomRule;
    [SerializeField] private CameraRegionTransitionRule exitToTopRule;
    [SerializeField, Min(0f)] private float enterFromLeftActivationOffset;
    [SerializeField, Min(0f)] private float enterFromLeftPlayerOffset;
    [SerializeField, Min(0f)] private float enterFromBottomActivationOffset;
    [SerializeField, Min(0f)] private float enterFromTopActivationOffset;
    [SerializeField, Min(0.01f)] private float transitionDuration = 0.75f;
    [SerializeField] private CameraRegionEaseType transitionEaseType = CameraRegionEaseType.EaseInOut;
    [SerializeField] private Color gizmoColor = new Color(0.35f, 0.8f, 1f, 0.18f);

    public string RegionId => regionId;
    public float LeftBound => leftBound;
    public float RightBound => rightBound;
    public bool UseVerticalBounds => useVerticalBounds;
    public float TopBound => topBound;
    public float BottomBound => bottomBound;
    public int Priority => priority;
    public CameraRegionTransitionRule EnterFromLeftRule => enterFromLeftRule;
    public CameraRegionTransitionRule EnterFromRightRule => enterFromRightRule;
    public CameraRegionTransitionRule ExitToLeftRule => exitToLeftRule;
    public CameraRegionTransitionRule ExitToRightRule => exitToRightRule;
    public CameraRegionTransitionRule EnterFromBottomRule => enterFromBottomRule;
    public CameraRegionTransitionRule EnterFromTopRule => enterFromTopRule;
    public CameraRegionTransitionRule ExitToBottomRule => exitToBottomRule;
    public CameraRegionTransitionRule ExitToTopRule => exitToTopRule;
    public float EnterFromLeftActivationOffset => enterFromLeftActivationOffset;
    public float EnterFromLeftPlayerOffset => enterFromLeftPlayerOffset;
    public float EnterFromBottomActivationOffset => enterFromBottomActivationOffset;
    public float EnterFromTopActivationOffset => enterFromTopActivationOffset;
    public float TransitionDuration => transitionDuration;
    public CameraRegionEaseType TransitionEaseType => transitionEaseType;

    public bool Contains(Vector3 worldPosition)
    {
        if (worldPosition.x < leftBound || worldPosition.x > rightBound)
        {
            return false;
        }

        if (!useVerticalBounds)
        {
            return true;
        }

        return worldPosition.y >= bottomBound && worldPosition.y <= topBound;
    }

    public float GetCenterX()
    {
        return (leftBound + rightBound) * 0.5f;
    }

    public float GetCenterY()
    {
        return useVerticalBounds ? (topBound + bottomBound) * 0.5f : transform.position.y;
    }

    private void OnValidate()
    {
        if (rightBound < leftBound)
        {
            rightBound = leftBound;
        }

        if (topBound < bottomBound)
        {
            topBound = bottomBound;
        }

        if (transitionDuration < 0.01f)
        {
            transitionDuration = 0.01f;
        }

        if (enterFromLeftPlayerOffset < 0f)
        {
            enterFromLeftPlayerOffset = 0f;
        }

        enterFromLeftActivationOffset = Mathf.Clamp(
            enterFromLeftActivationOffset,
            0f,
            rightBound - leftBound);

        var verticalHeight = topBound - bottomBound;
        enterFromBottomActivationOffset = Mathf.Clamp(enterFromBottomActivationOffset, 0f, verticalHeight);
        enterFromTopActivationOffset = Mathf.Clamp(enterFromTopActivationOffset, 0f, verticalHeight);
    }

    private void OnDrawGizmos()
    {
        var width = Mathf.Max(0.01f, rightBound - leftBound);
        var height = useVerticalBounds ? Mathf.Max(0.01f, topBound - bottomBound) : 10f;
        var centerY = GetCenterY();
        var center = new Vector3((leftBound + rightBound) * 0.5f, centerY, transform.position.z);
        var size = new Vector3(width, height, 0.1f);

        Gizmos.color = gizmoColor;
        Gizmos.DrawCube(center, size);

        Gizmos.color = new Color(gizmoColor.r, gizmoColor.g, gizmoColor.b, 0.9f);
        Gizmos.DrawWireCube(center, size);
    }
}
