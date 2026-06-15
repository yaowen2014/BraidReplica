using UnityEngine;

public static class IgnoreTimeRewindInheritanceUtility
{
    public static void ApplyFromSpawner(Component spawner, GameObject spawnedObject)
    {
        if (spawner == null || spawnedObject == null)
        {
            return;
        }

        if (spawner.GetComponent<IgnoreTimeRewind>() == null)
        {
            return;
        }

        if (spawnedObject.GetComponent<IgnoreTimeRewind>() != null)
        {
            return;
        }

        spawnedObject.AddComponent<IgnoreTimeRewind>();
    }
}
