using UnityEngine;

[ExecuteAlways]
[DisallowMultipleComponent]
public sealed class CannonFacingController : MonoBehaviour
{
    public enum FacingDirection
    {
        Right = 0,
        Left = 1
    }

    private const string FacingRootPath = "FacingRoot";

    [SerializeField] private FacingDirection facingDirection = FacingDirection.Right;

    public FacingDirection Facing => facingDirection;

    private void Awake()
    {
        if (Application.isPlaying)
        {
            ApplyFacing();
        }
    }

    private void OnEnable()
    {
        if (Application.isPlaying)
        {
            ApplyFacing();
        }
    }

    private void OnValidate()
    {
        facingDirection = facingDirection == FacingDirection.Left
            ? FacingDirection.Left
            : FacingDirection.Right;
    }

    public void SetFacingDirection(FacingDirection direction)
    {
        facingDirection = direction;
        ApplyFacing();
    }

    [ContextMenu("Apply Facing")]
    public void ApplyFacing()
    {
        ApplyLocalMirror(transform.Find(FacingRootPath));
    }

    private void ApplyLocalMirror(Transform target)
    {
        if (target == null)
        {
            return;
        }

        var localScale = target.localScale;
        var targetSign = facingDirection == FacingDirection.Left ? -1f : 1f;
        localScale.x = Mathf.Abs(localScale.x) * targetSign;
        target.localScale = localScale;
    }

}
