using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

[DefaultExecutionOrder(-900)]
public sealed class KC002MovementTraceDebug : MonoBehaviour
{
    private const float MarkerLifetimeSeconds = 4f;
    private const float MarkerWidth = 0.6f;
    private const float MarkerHeight = 0.6f;

    private struct Marker
    {
        public GameObject Visual;
        public float ExpiresAt;
    }

    private static KC002MovementTraceDebug instance;
    private static Sprite markerSprite;

    private readonly List<Marker> markers = new();
    private bool isEnabled;

    public static bool IsEnabled => instance != null && instance.isEnabled;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (instance == null)
        {
            var host = new GameObject(nameof(KC002MovementTraceDebug));
            DontDestroyOnLoad(host);
            instance = host.AddComponent<KC002MovementTraceDebug>();
        }

        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        AttachEmitters();
    }

    public static void Record(Vector3 position, Color color)
    {
        if (instance == null || !instance.isEnabled)
        {
            return;
        }

        instance.RecordInternal(position, color);
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (instance != null)
        {
            instance.ClearMarkers();
        }

        AttachEmitters();
    }

    private static void AttachEmitters()
    {
        var scene = SceneManager.GetActiveScene();
        if (scene.name != "KC002_TimeRewind")
        {
            return;
        }

        TryAttachEmitter("Player");
        TryAttachEmitter("Enemy");
    }

    private static void TryAttachEmitter(string objectName)
    {
        var target = GameObject.Find(objectName);
        if (target == null || target.GetComponent<KC002MovementTraceEmitter>() != null)
        {
            return;
        }

        target.AddComponent<KC002MovementTraceEmitter>();
    }

    private void Update()
    {
        var keyboard = Keyboard.current;
        if (keyboard?.f2Key.wasPressedThisFrame ?? false)
        {
            isEnabled = !isEnabled;

            if (!isEnabled)
            {
                ClearMarkers();
            }
        }

        ExpireMarkers();
    }

    private void RecordInternal(Vector3 position, Color color)
    {
        var markerObject = new GameObject("KC002TracePoint");
        markerObject.transform.SetParent(transform, false);
        markerObject.transform.position = new Vector3(position.x, position.y, 0f);
        markerObject.transform.localScale = new Vector3(MarkerWidth, MarkerHeight, 1f);

        var renderer = markerObject.AddComponent<SpriteRenderer>();
        renderer.sprite = GetMarkerSprite();
        renderer.color = color;
        renderer.sortingOrder = short.MaxValue;

        markers.Add(new Marker
        {
            Visual = markerObject,
            ExpiresAt = Time.unscaledTime + MarkerLifetimeSeconds
        });
    }

    private void ExpireMarkers()
    {
        var now = Time.unscaledTime;

        for (var i = markers.Count - 1; i >= 0; i--)
        {
            if (now < markers[i].ExpiresAt)
            {
                continue;
            }

            if (markers[i].Visual != null)
            {
                Destroy(markers[i].Visual);
            }

            markers.RemoveAt(i);
        }
    }

    private void ClearMarkers()
    {
        for (var i = 0; i < markers.Count; i++)
        {
            if (markers[i].Visual != null)
            {
                Destroy(markers[i].Visual);
            }
        }

        markers.Clear();
    }

    private static Sprite GetMarkerSprite()
    {
        if (markerSprite != null)
        {
            return markerSprite;
        }

        markerSprite = Sprite.Create(
            Texture2D.whiteTexture,
            new Rect(0f, 0f, Texture2D.whiteTexture.width, Texture2D.whiteTexture.height),
            new Vector2(0.5f, 0.5f),
            100f);

        return markerSprite;
    }
}
