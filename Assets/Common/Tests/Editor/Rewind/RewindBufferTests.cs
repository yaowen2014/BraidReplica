using System;
using System.Reflection;
using NUnit.Framework;

public sealed class RewindBufferTests
{
    [Test]
    public void ConstructorDefersSamplePageAllocationUntilFirstCapture()
    {
        var buffer = new RewindBuffer<int>(30001);
        var pagesField = typeof(RewindBuffer<int>).GetField(
            "pages",
            BindingFlags.Instance | BindingFlags.NonPublic);

        Assert.That(pagesField, Is.Not.Null);
        var pages = (Array)pagesField.GetValue(buffer);
        Assert.That(pages.Length, Is.EqualTo(235));
        Assert.That(pages.GetValue(0), Is.Null);

        var value = 42;
        RewindTimelineFrameContext.BeginCapture(1);
        buffer.Push(in value);

        Assert.That(pages.GetValue(0), Is.Not.Null);
        Assert.That(buffer.Count, Is.EqualTo(1));
    }

    [Test]
    public void FutureBranchIsDiscardedAndRestorationUsesTheNewTimeline()
    {
        var buffer = new RewindBuffer<int>(3);
        Push(buffer, 1, 10);
        Push(buffer, 2, 20);

        Assert.That(TryRestore(buffer, 1, out var firstValue), Is.True);
        Assert.That(firstValue, Is.EqualTo(10));

        Push(buffer, 3, 30);

        Assert.That(TryRestore(buffer, 2, out _), Is.False);
        Assert.That(TryRestore(buffer, 3, out var branchValue), Is.True);
        Assert.That(branchValue, Is.EqualTo(30));
    }

    [Test]
    public void CapacityEvictsOnlyTheOldestFrame()
    {
        var buffer = new RewindBuffer<int>(2);
        Push(buffer, 1, 10);
        Push(buffer, 2, 20);
        Push(buffer, 3, 30);

        Assert.That(buffer.Count, Is.EqualTo(2));
        Assert.That(TryRestore(buffer, 1, out _), Is.False);
        Assert.That(TryRestore(buffer, 2, out var secondValue), Is.True);
        Assert.That(secondValue, Is.EqualTo(20));
        Assert.That(TryRestore(buffer, 3, out var thirdValue), Is.True);
        Assert.That(thirdValue, Is.EqualTo(30));
    }

    private static void Push(RewindBuffer<int> buffer, long frameId, int value)
    {
        RewindTimelineFrameContext.BeginCapture(frameId);
        buffer.Push(in value);
    }

    private static bool TryRestore(RewindBuffer<int> buffer, long frameId, out int value)
    {
        RewindTimelineFrameContext.BeginRestore(frameId);
        return buffer.TryStepBackward(out value);
    }
}
