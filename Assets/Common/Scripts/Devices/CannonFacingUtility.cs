using UnityEngine;

public static class CannonFacingUtility
{
    private const string FacingRootMuzzlePath = "FacingRoot/Barrel/Muzzle";
    private const string LegacyMuzzlePath = "Barrel/Muzzle";

    public static Transform FindMuzzleTransform(Transform cannonRoot)
    {
        if (cannonRoot == null)
        {
            return null;
        }

        return cannonRoot.Find(FacingRootMuzzlePath) ?? cannonRoot.Find(LegacyMuzzlePath);
    }

    public static Vector2 GetWorldRight(Transform muzzleTransform)
    {
        if (muzzleTransform == null)
        {
            return Vector2.right;
        }

        var direction = (Vector2)muzzleTransform.localToWorldMatrix.MultiplyVector(Vector3.right);
        return direction.sqrMagnitude > Mathf.Epsilon ? direction.normalized : Vector2.right;
    }
}
