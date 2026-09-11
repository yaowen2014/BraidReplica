using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class CameraRegionControllerInitialPositioningTests
{
    private const BindingFlags InstanceMethodFlags = BindingFlags.Instance | BindingFlags.NonPublic;

    [Test]
    public void FirstUpdateSnapsToTheResolvedRegionTargetWithoutEnteringPanState()
    {
        var cameraObject = new GameObject("Camera Region Initial Position Test");
        var playerObject = new GameObject("Camera Region Initial Position Player");
        var regionObject = new GameObject("Camera Region Initial Position Region");
        try
        {
            cameraObject.transform.position = new Vector3(-80f, -40f, -10f);
            var camera = cameraObject.AddComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = 5f;

            playerObject.transform.position = new Vector3(12f, 3f, 0f);
            var region = ConfigureRegion(regionObject, -100f, 100f, 100f, -100f);
            var controller = ConfigureController(cameraObject.AddComponent<CameraRegionController>(), playerObject.transform, region);
            var expectedZ = cameraObject.transform.position.z;

            InvokeLateUpdate(controller);

            Assert.That(cameraObject.transform.position, Is.EqualTo(new Vector3(12f, 3f, expectedZ)));
            Assert.That(controller.CurrentRegion, Is.EqualTo(region));
            Assert.That(controller.CurrentState, Is.EqualTo(CameraRegionControllerState.CenterFollow));
        }
        finally
        {
            Object.DestroyImmediate(regionObject);
            Object.DestroyImmediate(playerObject);
            Object.DestroyImmediate(cameraObject);
        }
    }

    [Test]
    public void RegionChangeAfterInitialPositioningStillBeginsAPan()
    {
        var cameraObject = new GameObject("Camera Region Transition Test");
        var playerObject = new GameObject("Camera Region Transition Player");
        var firstRegionObject = new GameObject("Camera Region Transition First Region");
        var secondRegionObject = new GameObject("Camera Region Transition Second Region");
        try
        {
            cameraObject.transform.position = new Vector3(-60f, 0f, -10f);
            var camera = cameraObject.AddComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = 5f;

            playerObject.transform.position = new Vector3(-20f, 0f, 0f);
            var firstRegion = ConfigureRegion(firstRegionObject, -100f, -1f, 100f, -100f);
            var secondRegion = ConfigureRegion(secondRegionObject, 1f, 100f, 100f, -100f);
            var controller = ConfigureController(
                cameraObject.AddComponent<CameraRegionController>(),
                playerObject.transform,
                firstRegion,
                secondRegion);

            InvokeLateUpdate(controller);
            playerObject.transform.position = new Vector3(20f, 0f, 0f);
            InvokeLateUpdate(controller);

            Assert.That(controller.CurrentRegion, Is.EqualTo(secondRegion));
            Assert.That(controller.CurrentState, Is.EqualTo(CameraRegionControllerState.PanToTarget));
        }
        finally
        {
            Object.DestroyImmediate(secondRegionObject);
            Object.DestroyImmediate(firstRegionObject);
            Object.DestroyImmediate(playerObject);
            Object.DestroyImmediate(cameraObject);
        }
    }

    [Test]
    public void ParallaxBaselineCapturedAfterInitialPositioningDoesNotMoveLayer()
    {
        var cameraObject = new GameObject("Camera Region Parallax Test");
        var playerObject = new GameObject("Camera Region Parallax Player");
        var regionObject = new GameObject("Camera Region Parallax Region");
        var parallaxObject = new GameObject("Camera Region Parallax Background");
        try
        {
            cameraObject.transform.position = new Vector3(-50f, 0f, -10f);
            var camera = cameraObject.AddComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = 5f;

            playerObject.transform.position = new Vector3(16f, 0f, 0f);
            var region = ConfigureRegion(regionObject, -100f, 100f, 100f, -100f);
            var controller = ConfigureController(cameraObject.AddComponent<CameraRegionController>(), playerObject.transform, region);

            var layerObject = new GameObject("Layer");
            layerObject.transform.SetParent(parallaxObject.transform, false);
            layerObject.transform.localPosition = new Vector3(4f, 2f, 0f);
            var layer = layerObject.AddComponent<ParallaxLayer>();
            var parallax = parallaxObject.AddComponent<ParallaxBackgroundSystem>();
            ConfigureParallax(parallax, camera);

            InvokeLateUpdate(controller);
            InvokeLateUpdate(parallax);
            InvokeLateUpdate(parallax);

            Assert.That(layerObject.transform.localPosition, Is.EqualTo(new Vector3(4f, 2f, 0f)));
            Assert.That(layer.IsActivated, Is.True);
        }
        finally
        {
            Object.DestroyImmediate(parallaxObject);
            Object.DestroyImmediate(regionObject);
            Object.DestroyImmediate(playerObject);
            Object.DestroyImmediate(cameraObject);
        }
    }

    private static CameraRegionController ConfigureController(
        CameraRegionController controller,
        Transform target,
        params CameraRegion2D[] regions)
    {
        var serializedController = new SerializedObject(controller);
        serializedController.FindProperty("target").objectReferenceValue = target;
        serializedController.FindProperty("autoResolveTarget").boolValue = false;
        serializedController.FindProperty("autoFindRegions").boolValue = false;

        var serializedRegions = serializedController.FindProperty("regions");
        serializedRegions.arraySize = regions.Length;
        for (var i = 0; i < regions.Length; i++)
        {
            serializedRegions.GetArrayElementAtIndex(i).objectReferenceValue = regions[i];
        }

        serializedController.ApplyModifiedPropertiesWithoutUndo();
        InvokeLifecycleMethod(controller, "Awake");
        InvokeLifecycleMethod(controller, "OnEnable");
        return controller;
    }

    private static CameraRegion2D ConfigureRegion(
        GameObject regionObject,
        float leftBound,
        float rightBound,
        float topBound,
        float bottomBound)
    {
        var region = regionObject.AddComponent<CameraRegion2D>();
        var serializedRegion = new SerializedObject(region);
        serializedRegion.FindProperty("leftBound").floatValue = leftBound;
        serializedRegion.FindProperty("rightBound").floatValue = rightBound;
        serializedRegion.FindProperty("topBound").floatValue = topBound;
        serializedRegion.FindProperty("bottomBound").floatValue = bottomBound;
        serializedRegion.ApplyModifiedPropertiesWithoutUndo();
        return region;
    }

    private static void ConfigureParallax(ParallaxBackgroundSystem parallax, Camera targetCamera)
    {
        var serializedParallax = new SerializedObject(parallax);
        serializedParallax.FindProperty("targetCamera").objectReferenceValue = targetCamera;
        serializedParallax.FindProperty("autoFindChildLayers").boolValue = true;
        serializedParallax.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void InvokeLateUpdate(MonoBehaviour behaviour)
    {
        InvokeLifecycleMethod(behaviour, "LateUpdate");
    }

    private static void InvokeLifecycleMethod(MonoBehaviour behaviour, string methodName)
    {
        var method = behaviour.GetType().GetMethod(methodName, InstanceMethodFlags);
        Assert.That(method, Is.Not.Null, $"Missing {methodName} on {behaviour.GetType().Name}.");
        method.Invoke(behaviour, null);
    }
}
