using UnityEngine;

[DisallowMultipleComponent]
public sealed class SpatialAudioDemoCameraFollow : MonoBehaviour
{
    [SerializeField] private Transform target;
    [SerializeField] private float cameraY;
    [SerializeField] private float cameraZ = -10f;

    public void Configure(Transform valueTarget, float valueCameraY, float valueCameraZ)
    {
        target = valueTarget;
        cameraY = valueCameraY;
        cameraZ = valueCameraZ;
    }

    private void LateUpdate()
    {
        if (target != null)
        {
            transform.position = new Vector3(target.position.x, cameraY, cameraZ);
        }
    }
}
