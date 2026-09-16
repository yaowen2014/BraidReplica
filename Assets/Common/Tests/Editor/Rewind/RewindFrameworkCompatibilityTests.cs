using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public sealed class RewindFrameworkCompatibilityTests
{
    [Test]
    public void LegacyTransformComponentInstallsOnlyTheCentralizedTransformChannel()
    {
        var gameObject = new GameObject("Legacy Transform Compatibility Test");
        try
        {
            var compatibility = gameObject.AddComponent<RewindableTransform>();
            InvokeAwake(compatibility);

            Assert.That(compatibility, Is.Not.InstanceOf<IRewindable>());
            Assert.That(gameObject.GetComponent<RewindEntity>(), Is.Not.Null);
            Assert.That(gameObject.GetComponent<RewindTransformStateChannel>(), Is.Not.Null);
        }
        finally
        {
            Object.DestroyImmediate(gameObject);
        }
    }

    [Test]
    public void LegacyRigidbodyComponentInstallsOnlyTheCentralizedRigidbodyChannel()
    {
        var gameObject = new GameObject("Legacy Rigidbody Compatibility Test");
        try
        {
            gameObject.AddComponent<Rigidbody2D>();
            var compatibility = gameObject.AddComponent<RewindableRigidbody2D>();
            InvokeAwake(compatibility);

            Assert.That(compatibility, Is.Not.InstanceOf<IRewindable>());
            Assert.That(gameObject.GetComponent<RewindEntity>(), Is.Not.Null);
            Assert.That(gameObject.GetComponent<RewindTransformStateChannel>(), Is.Not.Null);
            Assert.That(gameObject.GetComponent<RewindRigidbody2DStateChannel>(), Is.Not.Null);
        }
        finally
        {
            Object.DestroyImmediate(gameObject);
        }
    }

    [Test]
    public void LegacyAnimatorComponentInstallsOnlyTheCentralizedAnimatorChannel()
    {
        var gameObject = new GameObject("Legacy Animator Compatibility Test");
        try
        {
            gameObject.AddComponent<Animator>();
            var compatibility = gameObject.AddComponent<RewindableAnimator>();
            InvokeStart(compatibility);

            Assert.That(compatibility, Is.Not.InstanceOf<IRewindable>());
            Assert.That(gameObject.GetComponent<RewindEntity>(), Is.Not.Null);
            Assert.That(gameObject.GetComponent<RewindAnimatorStateChannel>(), Is.Not.Null);
        }
        finally
        {
            Object.DestroyImmediate(gameObject);
        }
    }

    [Test]
    public void NestedAnimatorFollowsItsOwnerWithoutCreatingAnotherRewindEntity()
    {
        var managerObject = new GameObject("Nested Animator Manager Test");
        var ownerObject = new GameObject("Nested Animator Owner Test");
        var visualObject = new GameObject("Nested Animator Visual Test");
        try
        {
            var manager = managerObject.AddComponent<TimeRewindManager>();
            InvokeAwake(manager);
            var owner = ownerObject.AddComponent<RewindEntity>();
            visualObject.transform.SetParent(ownerObject.transform);
            var animator = visualObject.AddComponent<Animator>();
            animator.speed = 0.65f;
            var compatibility = visualObject.AddComponent<RewindableAnimator>();

            InvokeStart(compatibility);

            var playbackController = visualObject.GetComponent<RewindNestedAnimatorPlaybackController>();
            Assert.That(visualObject.GetComponent<RewindEntity>(), Is.Null);
            Assert.That(visualObject.GetComponent<RewindAnimatorStateChannel>(), Is.Null);
            Assert.That(playbackController, Is.Not.Null);

            manager.SetRewinding(true);
            InvokeUpdate(playbackController);
            Assert.That(animator.speed, Is.Zero);

            manager.SetRewinding(false);
            InvokeUpdate(playbackController);
            Assert.That(animator.speed, Is.EqualTo(0.65f));
            Assert.That(owner, Is.Not.Null);
        }
        finally
        {
            Object.DestroyImmediate(managerObject);
            Object.DestroyImmediate(ownerObject);
        }
    }

    private static void InvokeAwake(MonoBehaviour component)
    {
        var method = component.GetType().GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(method, Is.Not.Null, $"{component.GetType().Name} must initialize its centralized channel in Awake.");
        method.Invoke(component, null);
    }

    private static void InvokeStart(MonoBehaviour component)
    {
        var method = component.GetType().GetMethod("Start", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(method, Is.Not.Null, $"{component.GetType().Name} must initialize its centralized channel in Start.");
        method.Invoke(component, null);
    }

    private static void InvokeUpdate(MonoBehaviour component)
    {
        var method = component.GetType().GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(method, Is.Not.Null, $"{component.GetType().Name} must respond to time control in Update.");
        method.Invoke(component, null);
    }
}
