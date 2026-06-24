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

    private const string BasePath = "Base";
    private const string BarrelPath = "Barrel";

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
        if (facingDirection == direction)
        {
            ApplyFacing();
            return;
        }

        facingDirection = direction;
        ApplyFacing();
    }

    private void ApplyFacing()
    {
        ApplyLocalMirror(transform.Find(BasePath));
        ApplyBarrelFacing(transform.Find(BarrelPath));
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

    private void ApplyBarrelFacing(Transform barrel)
    {
        if (barrel == null)
        {
            return;
        }

        var barrelScale = barrel.localScale;
        barrelScale.x = Mathf.Abs(barrelScale.x);
        barrel.localScale = barrelScale;

        barrel.localRotation = facingDirection == FacingDirection.Left
            ? Quaternion.Euler(0f, 0f, 180f)
            : Quaternion.identity;

        var spriteRenderer = barrel.GetComponent<SpriteRenderer>();
        if (spriteRenderer != null)
        {
            spriteRenderer.flipY = facingDirection == FacingDirection.Left;
        }
    }
}
