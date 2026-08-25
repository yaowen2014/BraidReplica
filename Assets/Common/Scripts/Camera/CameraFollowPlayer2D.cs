using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public sealed class CameraVerticalBoundaryKeyframe
{
    [SerializeField] private float playerX;
    [SerializeField] private float bottomY;

    public float PlayerX => playerX;
    public float BottomY => bottomY;

    internal void SetPosition(float newPlayerX, float newBottomY)
    {
        playerX = newPlayerX;
        bottomY = newBottomY;
    }
}

[DisallowMultipleComponent]
[RequireComponent(typeof(Camera))]
public sealed class CameraFollowPlayer2D : MonoBehaviour
{
    [SerializeField] private Transform target;
    [SerializeField] private float leftBoundaryX = -10f;
    [SerializeField] private float rightBoundaryX = 10f;
    [Tooltip("按 Player X 严格升序配置。相邻关键点之间按玩家 X 线性插值；列表为空时保持原有固定 Y 跟随方式。")]
    [SerializeField] private List<CameraVerticalBoundaryKeyframe> verticalBoundaryKeyframes = new();

    private Camera cachedCamera;
    private float fixedY;
    private float fixedZ;
    private PlayerController targetPlayer;

    public bool HasVerticalBoundaryKeyframes => verticalBoundaryKeyframes != null && verticalBoundaryKeyframes.Count > 0;
    public int VerticalBoundaryKeyframeCount => verticalBoundaryKeyframes?.Count ?? 0;

    public Vector2 GetVerticalBoundaryKeyframePosition(int index)
    {
        var keyframe = GetVerticalBoundaryKeyframe(index);
        return new Vector2(keyframe.PlayerX, keyframe.BottomY);
    }

    public void SetVerticalBoundaryKeyframePosition(int index, Vector2 position)
    {
        var keyframe = GetVerticalBoundaryKeyframe(index);
        keyframe.SetPosition(position.x, position.y);
    }

    public void InsertVerticalBoundaryKeyframe(int index, Vector2 position)
    {
        verticalBoundaryKeyframes ??= new List<CameraVerticalBoundaryKeyframe>();
        if (index < 0 || index > verticalBoundaryKeyframes.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }

        var keyframe = new CameraVerticalBoundaryKeyframe();
        keyframe.SetPosition(position.x, position.y);
        verticalBoundaryKeyframes.Insert(index, keyframe);
    }

    public void RemoveVerticalBoundaryKeyframe(int index)
    {
        verticalBoundaryKeyframes.RemoveAt(index);
    }

    private void Awake()
    {
        cachedCamera = GetComponent<Camera>();
        fixedY = transform.position.y;
        fixedZ = transform.position.z;
    }

    private void LateUpdate()
    {
        if (target == null)
        {
            TryResolveTarget();
            if (target == null)
            {
                return;
            }
        }

        if (cachedCamera == null)
        {
            cachedCamera = GetComponent<Camera>();
        }

        if (targetPlayer == null || targetPlayer.transform != target)
        {
            targetPlayer = target != null ? target.GetComponent<PlayerController>() : null;
        }

        if (targetPlayer != null && targetPlayer.IsDead)
        {
            return;
        }

        var desiredX = target.position.x;
        var halfWidth = GetHalfViewWidth();
        var minCenterX = leftBoundaryX + halfWidth;
        var maxCenterX = rightBoundaryX - halfWidth;

        var nextX = minCenterX > maxCenterX
            ? (leftBoundaryX + rightBoundaryX) * 0.5f
            : Mathf.Clamp(desiredX, minCenterX, maxCenterX);

        var nextY = TryGetVerticalBottomBoundary(target.position.x, out var bottomBoundaryY)
            ? bottomBoundaryY + GetHalfViewHeight()
            : fixedY;
        transform.position = new Vector3(nextX, nextY, fixedZ);
    }

    public bool TryGetVerticalBottomBoundary(float playerX, out float bottomBoundaryY)
    {
        if (!HasVerticalBoundaryKeyframes)
        {
            bottomBoundaryY = 0f;
            return false;
        }

        CameraVerticalBoundaryKeyframe previousKeyframe = null;
        for (var i = 0; i < verticalBoundaryKeyframes.Count; i++)
        {
            var keyframe = verticalBoundaryKeyframes[i];
            if (keyframe == null)
            {
                continue;
            }

            if (previousKeyframe == null)
            {
                if (playerX < keyframe.PlayerX)
                {
                    bottomBoundaryY = keyframe.BottomY;
                    return true;
                }

                previousKeyframe = keyframe;
                continue;
            }

            if (playerX < keyframe.PlayerX)
            {
                var interpolation = Mathf.InverseLerp(previousKeyframe.PlayerX, keyframe.PlayerX, playerX);
                bottomBoundaryY = Mathf.Lerp(previousKeyframe.BottomY, keyframe.BottomY, interpolation);
                return true;
            }

            previousKeyframe = keyframe;
        }

        if (previousKeyframe != null)
        {
            bottomBoundaryY = previousKeyframe.BottomY;
            return true;
        }

        bottomBoundaryY = 0f;
        return false;
    }

    private void OnValidate()
    {
        if (rightBoundaryX < leftBoundaryX)
        {
            rightBoundaryX = leftBoundaryX;
        }

        if (verticalBoundaryKeyframes == null)
        {
            return;
        }

        CameraVerticalBoundaryKeyframe previousKeyframe = null;
        for (var i = 0; i < verticalBoundaryKeyframes.Count; i++)
        {
            var keyframe = verticalBoundaryKeyframes[i];
            if (keyframe == null)
            {
                continue;
            }

            if (previousKeyframe != null && keyframe.PlayerX <= previousKeyframe.PlayerX)
            {
                Debug.LogWarning(
                    $"{nameof(CameraFollowPlayer2D)} on '{name}' requires vertical boundary keyframes to have strictly increasing Player X values.",
                    this);
                return;
            }

            previousKeyframe = keyframe;
        }
    }

    private void TryResolveTarget()
    {
        var player = GameObject.Find("Player");
        if (player != null)
        {
            target = player.transform;
        }
    }

    private CameraVerticalBoundaryKeyframe GetVerticalBoundaryKeyframe(int index)
    {
        if (verticalBoundaryKeyframes == null || index < 0 || index >= verticalBoundaryKeyframes.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }

        var keyframe = verticalBoundaryKeyframes[index];
        if (keyframe == null)
        {
            throw new InvalidOperationException($"Vertical boundary keyframe at index {index} is null.");
        }

        return keyframe;
    }

    private float GetHalfViewWidth()
    {
        if (cachedCamera == null)
        {
            return 0f;
        }

        if (!cachedCamera.orthographic)
        {
            return 0f;
        }

        return cachedCamera.orthographicSize * cachedCamera.aspect;
    }

    private float GetHalfViewHeight()
    {
        return cachedCamera == null || !cachedCamera.orthographic ? 0f : cachedCamera.orthographicSize;
    }
}
