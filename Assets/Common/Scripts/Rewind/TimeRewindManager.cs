using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

[DefaultExecutionOrder(-1000)]
public sealed class TimeRewindManager : MonoBehaviour
{
    [SerializeField, Min(1f)] private float rewindDurationSeconds = 10f;
    [SerializeField] private Key rewindKey = Key.LeftShift;
    [SerializeField] private Key alternateRewindKey = Key.RightShift;

    private readonly List<IRewindable> rewindables = new();
    private bool isRewinding;

    public static TimeRewindManager Instance { get; private set; }

    public bool IsRewinding => isRewinding;
    public int BufferCapacity => Mathf.Max(1, Mathf.CeilToInt(rewindDurationSeconds / Time.fixedDeltaTime));
    public bool IsRewindingFor(Component component) => isRewinding && !ShouldIgnore(component);

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    public void Register(IRewindable rewindable)
    {
        if (rewindable == null || rewindables.Contains(rewindable))
        {
            return;
        }

        rewindables.Add(rewindable);
    }

    public void Unregister(IRewindable rewindable)
    {
        rewindables.Remove(rewindable);
    }

    private void Update()
    {
        var keyboard = Keyboard.current;
        var shouldRewind = keyboard != null &&
            ((keyboard[rewindKey]?.isPressed ?? false) || (keyboard[alternateRewindKey]?.isPressed ?? false));

        SetRewinding(shouldRewind);
    }

    public void SetRewinding(bool shouldRewind)
    {
        if (shouldRewind == isRewinding)
        {
            return;
        }

        isRewinding = shouldRewind;

        for (var i = 0; i < rewindables.Count; i++)
        {
            if (ShouldIgnore(rewindables[i]))
            {
                continue;
            }

            if (isRewinding)
            {
                rewindables[i].OnRewindStart();
            }
            else
            {
                rewindables[i].OnRewindEnd();
            }
        }
    }

    private void FixedUpdate()
    {
        for (var i = 0; i < rewindables.Count; i++)
        {
            if (ShouldIgnore(rewindables[i]))
            {
                continue;
            }

            if (isRewinding)
            {
                rewindables[i].StepBackward();
            }
            else
            {
                rewindables[i].CaptureSnapshot();
            }
        }
    }

    private static bool ShouldIgnore(IRewindable rewindable)
    {
        return rewindable is Component component && ShouldIgnore(component);
    }

    private static bool ShouldIgnore(Component component)
    {
        return component != null && component.GetComponent<IgnoreTimeRewind>() != null;
    }
}
