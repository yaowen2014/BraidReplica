using UnityEngine;

[DisallowMultipleComponent]
public sealed class CameraRegion2D : MonoBehaviour
{
    [SerializeField] private string regionId = "Region";
    [SerializeField] private float leftBound = -10f;
    [SerializeField] private float rightBound = 10f;
    [SerializeField] private float topBound = 5f;
    [SerializeField] private float bottomBound = -5f;
    [SerializeField, Min(0f)] private float enterFromLeftActivationOffset;
    [SerializeField, Min(0f)] private float enterFromTopActivationOffset;
    [SerializeField, Min(0.01f)] private float transitionDuration = 0.75f;
    [SerializeField] private Color gizmoColor = new Color(0.35f, 0.8f, 1f, 0.18f);

    public string RegionId => regionId;
    public float LeftBound => leftBound;
    public float RightBound => rightBound;
    public float TopBound => topBound;
    public float BottomBound => bottomBound;
    public float EnterFromLeftActivationOffset => enterFromLeftActivationOffset;
    public float EnterFromTopActivationOffset => enterFromTopActivationOffset;
    public float TransitionDuration => transitionDuration;

    public bool Contains(Vector3 worldPosition)
    {
        return worldPosition.x >= leftBound
               && worldPosition.x <= rightBound
               && worldPosition.y >= bottomBound
               && worldPosition.y <= topBound;
    }

    public bool IsActivationSatisfied(Vector3 worldPosition)
    {
        return worldPosition.x >= leftBound + enterFromLeftActivationOffset
               && worldPosition.y <= topBound - enterFromTopActivationOffset;
    }

    public float GetCenterX()
    {
        return (leftBound + rightBound) * 0.5f;
    }

    public float GetCenterY()
    {
        return (topBound + bottomBound) * 0.5f;
    }

    private void OnValidate()
    {
        rightBound = Mathf.Max(rightBound, leftBound);
        topBound = Mathf.Max(topBound, bottomBound);
        transitionDuration = Mathf.Max(0.01f, transitionDuration);

        enterFromLeftActivationOffset = Mathf.Clamp(
            enterFromLeftActivationOffset,
            0f,
            rightBound - leftBound);
        enterFromTopActivationOffset = Mathf.Clamp(
            enterFromTopActivationOffset,
            0f,
            topBound - bottomBound);
    }

    #if UNITY_EDITOR
    public Bounds GetSceneViewDisplayBounds()
    {
        var width = Mathf.Max(0.01f, rightBound - leftBound);
        var height = Mathf.Max(0.01f, topBound - bottomBound);
        var center = new Vector3((leftBound + rightBound) * 0.5f, GetCenterY(), transform.position.z);
        return new Bounds(center, new Vector3(width, height, 0.1f));
    }

    public Color SceneViewDisplayColor => gizmoColor;
    #endif
}
