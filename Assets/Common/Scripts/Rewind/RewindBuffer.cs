using System;
using System.Collections.Generic;

public sealed class RewindBuffer<T>
{
    private readonly int capacity;
    private readonly List<T> items;
    private int currentIndex = -1;

    public RewindBuffer(int capacity)
    {
        if (capacity <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(capacity));
        }

        this.capacity = capacity;
        items = new List<T>(capacity);
    }

    public int Count => items.Count;
    public int Capacity => capacity;
    public int CurrentIndex => currentIndex;
    public bool CanStepBackward => currentIndex > 0;
    public bool CanStepForward => currentIndex >= 0 && currentIndex < items.Count - 1;

    public void Clear()
    {
        items.Clear();
        currentIndex = -1;
    }

    public void Push(in T item)
    {
        if (CanStepForward)
        {
            items.RemoveRange(currentIndex + 1, items.Count - currentIndex - 1);
        }

        items.Add(item);
        if (items.Count > capacity)
        {
            items.RemoveAt(0);
        }

        currentIndex = items.Count - 1;
    }

    public bool TryStepBackward(out T item)
    {
        if (!CanStepBackward)
        {
            item = default;
            return false;
        }

        currentIndex--;
        item = items[currentIndex];
        return true;
    }

    public bool TryStepForward(out T item)
    {
        if (!CanStepForward)
        {
            item = default;
            return false;
        }

        currentIndex++;
        item = items[currentIndex];
        return true;
    }
}
