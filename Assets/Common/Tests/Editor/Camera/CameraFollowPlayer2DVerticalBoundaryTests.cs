using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class CameraFollowPlayer2DVerticalBoundaryTests
{
    [TestCase(-2f, 0f)]
    [TestCase(0f, 0f)]
    [TestCase(10f, 0f)]
    [TestCase(15f, -2.5f)]
    [TestCase(20f, -5f)]
    [TestCase(25f, -5f)]
    [TestCase(30f, -5f)]
    [TestCase(35f, -7.5f)]
    [TestCase(40f, -10f)]
    [TestCase(50f, -10f)]
    public void VerticalBottomBoundaryUsesConfiguredKeyframes(float playerX, float expectedBottomY)
    {
        var cameraObject = new GameObject("Camera Follow Test");
        try
        {
            var follow = cameraObject.AddComponent<CameraFollowPlayer2D>();
            ConfigureKeyframes(follow);

            var wasResolved = follow.TryGetVerticalBottomBoundary(playerX, out var actualBottomY);

            Assert.That(wasResolved, Is.True);
            Assert.That(actualBottomY, Is.EqualTo(expectedBottomY).Within(0.0001f));
        }
        finally
        {
            Object.DestroyImmediate(cameraObject);
        }
    }

    [Test]
    public void VerticalBottomBoundaryIsDisabledWhenNoKeyframesAreConfigured()
    {
        var cameraObject = new GameObject("Camera Follow Test");
        try
        {
            var follow = cameraObject.AddComponent<CameraFollowPlayer2D>();

            var wasResolved = follow.TryGetVerticalBottomBoundary(15f, out _);

            Assert.That(wasResolved, Is.False);
        }
        finally
        {
            Object.DestroyImmediate(cameraObject);
        }
    }

    [Test]
    public void SceneEditingKeyframeApiInsertsMovesAndRemovesKeyframes()
    {
        var cameraObject = new GameObject("Camera Follow Test");
        try
        {
            var follow = cameraObject.AddComponent<CameraFollowPlayer2D>();

            follow.InsertVerticalBoundaryKeyframe(0, new Vector2(10f, -2f));
            follow.InsertVerticalBoundaryKeyframe(0, new Vector2(0f, 1f));
            follow.SetVerticalBoundaryKeyframePosition(1, new Vector2(12f, -4f));

            Assert.That(follow.VerticalBoundaryKeyframeCount, Is.EqualTo(2));
            Assert.That(follow.GetVerticalBoundaryKeyframePosition(0), Is.EqualTo(new Vector2(0f, 1f)));
            Assert.That(follow.GetVerticalBoundaryKeyframePosition(1), Is.EqualTo(new Vector2(12f, -4f)));

            follow.RemoveVerticalBoundaryKeyframe(0);

            Assert.That(follow.VerticalBoundaryKeyframeCount, Is.EqualTo(1));
            Assert.That(follow.GetVerticalBoundaryKeyframePosition(0), Is.EqualTo(new Vector2(12f, -4f)));
        }
        finally
        {
            Object.DestroyImmediate(cameraObject);
        }
    }

    private static void ConfigureKeyframes(CameraFollowPlayer2D follow)
    {
        var serializedFollow = new SerializedObject(follow);
        var keyframes = serializedFollow.FindProperty("verticalBoundaryKeyframes");
        keyframes.arraySize = 5;
        SetKeyframe(keyframes.GetArrayElementAtIndex(0), 0f, 0f);
        SetKeyframe(keyframes.GetArrayElementAtIndex(1), 10f, 0f);
        SetKeyframe(keyframes.GetArrayElementAtIndex(2), 20f, -5f);
        SetKeyframe(keyframes.GetArrayElementAtIndex(3), 30f, -5f);
        SetKeyframe(keyframes.GetArrayElementAtIndex(4), 40f, -10f);
        serializedFollow.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetKeyframe(SerializedProperty keyframe, float playerX, float bottomY)
    {
        keyframe.FindPropertyRelative("playerX").floatValue = playerX;
        keyframe.FindPropertyRelative("bottomY").floatValue = bottomY;
    }
}
