using System;

public sealed class RewindBuffer<T>
{
    private readonly T[] items;
    private int count;
    private int nextWriteIndex;

    public RewindBuffer(int capacity)
    {
        if (capacity <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(capacity));
        }

        items = new T[capacity];
    }

    public int Count => count;
    public int Capacity => items.Length;

    public void Clear()
    {
        count = 0;
        nextWriteIndex = 0;
    }

    public void Push(in T item)
    {
        items[nextWriteIndex] = item;
        nextWriteIndex = (nextWriteIndex + 1) % items.Length;

        if (count < items.Length)
        {
            count++;
        }
    }

    public bool TryPop(out T item)
    {
        if (count == 0)
        {
            item = default;
            return false;
        }

        nextWriteIndex = (nextWriteIndex - 1 + items.Length) % items.Length;
        item = items[nextWriteIndex];
        count--;
        return true;
    }
}
