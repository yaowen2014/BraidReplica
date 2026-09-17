using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public sealed class RewindFrameworkChannelBootstrapTests
{
    [Test]
    public void TransformBootstrapCreatesOneEntityAndTransformChannel()
    {
        var gameObject = new GameObject("Transform Channel Bootstrap Test");
        try
        {
            var entity = RewindFrameworkChannelBootstrap.EnsureTransformChannel(gameObject);

            Assert.That(entity, Is.EqualTo(gameObject.GetComponent<RewindEntity>()));
            Assert.That(gameObject.GetComponents<RewindEntity>(), Has.Length.EqualTo(1));
            Assert.That(gameObject.GetComponents<RewindTransformStateChannel>(), Has.Length.EqualTo(1));
        }
        finally
        {
            Object.DestroyImmediate(gameObject);
        }
    }

    [Test]
    public void RigidbodyBootstrapAlsoCreatesTheRootAnimatorChannel()
    {
        var gameObject = new GameObject("Rigidbody Animator Channel Bootstrap Test");
        try
        {
            gameObject.AddComponent<Rigidbody2D>();
            gameObject.AddComponent<Animator>();
            RewindFrameworkChannelBootstrap.EnsureRigidbody2DChannel(gameObject);
            RewindFrameworkChannelBootstrap.EnsureRigidbody2DChannel(gameObject);

            Assert.That(gameObject.GetComponents<RewindEntity>(), Has.Length.EqualTo(1));
            Assert.That(gameObject.GetComponents<RewindTransformStateChannel>(), Has.Length.EqualTo(1));
            Assert.That(gameObject.GetComponents<RewindRigidbody2DStateChannel>(), Has.Length.EqualTo(1));
            Assert.That(gameObject.GetComponents<RewindAnimatorStateChannel>(), Has.Length.EqualTo(1));
        }
        finally
        {
            Object.DestroyImmediate(gameObject);
        }
    }

    [Test]
    public void NestedAnimatorPlaybackControllerFollowsItsOwnerWithoutCreatingAnotherEntity()
    {
        var managerObject = new GameObject("Nested Animator Manager Test");
        var ownerObject = new GameObject("Nested Animator Owner Test");
        var visualObject = new GameObject("Nested Animator Visual Test");
        try
        {
            var manager = managerObject.AddComponent<TimeRewindManager>();
            InvokeAwake(manager);
            var owner = RewindFrameworkChannelBootstrap.EnsureTransformChannel(ownerObject);
            visualObject.transform.SetParent(ownerObject.transform);
            var animator = visualObject.AddComponent<Animator>();
            animator.speed = 0.65f;
            var playbackController = visualObject.AddComponent<RewindNestedAnimatorPlaybackController>();
            playbackController.SetOwner(owner);

            Assert.That(visualObject.GetComponent<RewindEntity>(), Is.Null);
            Assert.That(visualObject.GetComponent<RewindAnimatorStateChannel>(), Is.Null);

            manager.SetRewinding(true);
            InvokeUpdate(playbackController);
            Assert.That(animator.speed, Is.Zero);

            manager.SetRewinding(false);
            InvokeUpdate(playbackController);
            Assert.That(animator.speed, Is.EqualTo(0.65f));
        }
        finally
        {
            Object.DestroyImmediate(managerObject);
            Object.DestroyImmediate(ownerObject);
        }
    }

    private static void InvokeAwake(MonoBehaviour component)
    {
        Invoke(component, "Awake");
    }

    private static void InvokeUpdate(MonoBehaviour component)
    {
        Invoke(component, "Update");
    }

    private static void Invoke(MonoBehaviour component, string methodName)
    {
        var method = component.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(method, Is.Not.Null, $"Missing {methodName} on {component.GetType().Name}.");
        method.Invoke(component, null);
    }
}
