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
        ApplyFacing();
    }

    private void OnEnable()
    {
        ApplyFacing();
    }

    private void OnValidate()
    {
        ApplyFacing();
    }

    public void SetFacingDirection(FacingDirection direction)
    {
        facingDirection = direction;
        ApplyFacing();
    }

    private void ApplyFacing()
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
