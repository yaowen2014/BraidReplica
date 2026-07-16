using UnityEngine;

public static class IgnoreTimeRewindInheritanceUtility
{
    public static void ApplyForLinkedObjects(Component source)
    {
        if (source == null)
        {
            return;
        }

        var lever = source.GetComponent<LeverSwitch2D>();
        if (lever != null)
        {
            ApplyForLeverSwitch(lever);
        }

        var platform = source.GetComponent<SolidMovingPlatform>();
        if (platform != null)
        {
            ApplyForMovingPlatform(platform);
        }
    }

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

        ApplyIfNeeded(true, spawnedObject);
    }

    public static void ApplyIfNeeded(bool shouldIgnoreTimeRewind, GameObject target)
    {
        if (!shouldIgnoreTimeRewind || target == null)
        {
            return;
        }

        EnsureIgnoreTimeRewind(target);
    }

    public static void ApplyForLeverSwitch(LeverSwitch2D lever)
    {
        if (lever == null)
        {
            return;
        }

        var boundPlatform = lever.BoundPlatform;
        if (boundPlatform == null)
        {
            return;
        }

        var leverHasIgnore = HasIgnoreTimeRewind(lever);
        var platformHasIgnore = HasIgnoreTimeRewind(boundPlatform);
        if (leverHasIgnore && !platformHasIgnore)
        {
            EnsureIgnoreTimeRewind(boundPlatform.gameObject);
            platformHasIgnore = true;
        }

        if (platformHasIgnore && !leverHasIgnore)
        {
            EnsureIgnoreTimeRewind(lever.gameObject);
        }

        ApplyForMovingPlatform(boundPlatform);
    }

    public static void ApplyForMovingPlatform(SolidMovingPlatform platform)
    {
        if (platform == null)
        {
            return;
        }

        var platformHasIgnore = HasIgnoreTimeRewind(platform);
        var levers = Object.FindObjectsByType<LeverSwitch2D>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (var i = 0; i < levers.Length; i++)
        {
            var lever = levers[i];
            if (lever == null || lever.BoundPlatform != platform)
            {
                continue;
            }

            var leverHasIgnore = HasIgnoreTimeRewind(lever);
            if (leverHasIgnore && !platformHasIgnore)
            {
                EnsureIgnoreTimeRewind(platform.gameObject);
                platformHasIgnore = true;
            }

            if (platformHasIgnore && !leverHasIgnore)
            {
                EnsureIgnoreTimeRewind(lever.gameObject);
            }
        }
    }

    private static bool HasIgnoreTimeRewind(Component component)
    {
        return component != null && component.GetComponent<IgnoreTimeRewind>() != null;
    }

    private static void EnsureIgnoreTimeRewind(GameObject target)
    {
        if (target == null || target.GetComponent<IgnoreTimeRewind>() != null)
        {
            return;
        }

        target.AddComponent<IgnoreTimeRewind>();
    }
}
