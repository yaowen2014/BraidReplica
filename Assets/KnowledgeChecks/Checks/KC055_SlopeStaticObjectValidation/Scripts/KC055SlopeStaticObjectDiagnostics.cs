using System.Reflection;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class KC055SlopeStaticObjectDiagnostics : MonoBehaviour
{
    [SerializeField] private KeyPickup key;
    [SerializeField] private UsedKeyDrop usedKey;
    [SerializeField] private EnemyPatrol patrolEnemy;
    [SerializeField] private AmbushRabbitEnemy ambushRabbit;
    [SerializeField, Min(0f)] private float settleDuration = 1f;

    private Vector3 keyStart;
    private Vector3 usedKeyStart;
    private Vector3 patrolStart;
    private Vector3 ambushStart;
    private bool isMeasuring;
    private float measurementDuration;

    public string Summary { get; private set; } = "Waiting for slope objects to settle.";

    private void Start()
    {
        if (usedKey != null)
        {
            usedKey.DropAt(usedKey.transform.position, null);
        }

        ForceAmbushIdle();
    }

    private void FixedUpdate()
    {
        if (!isMeasuring)
        {
            if (Time.timeSinceLevelLoad < settleDuration)
            {
                return;
            }

            isMeasuring = true;
            keyStart = GetPosition(key);
            usedKeyStart = GetPosition(usedKey);
            patrolStart = GetPosition(patrolEnemy);
            ambushStart = GetPosition(ambushRabbit);
            return;
        }

        measurementDuration += Time.fixedDeltaTime;
        Summary = $"t={measurementDuration:F1}s  Key Δ={GetHorizontalDrift(key, keyStart):F3}  " +
                  $"UsedKey Δ={GetHorizontalDrift(usedKey, usedKeyStart):F3}  " +
                  $"Patrol Δ={GetHorizontalDrift(patrolEnemy, patrolStart):F3}  " +
                  $"Rabbit Δ={GetHorizontalDrift(ambushRabbit, ambushStart):F3}";
    }

    private void OnGUI()
    {
        GUI.Box(new Rect(16f, 16f, 900f, 70f), "KC055 - Slope Static Object Validation");
        GUI.Label(new Rect(30f, 43f, 860f, 24f), Summary);
    }

    private void ForceAmbushIdle()
    {
        if (ambushRabbit == null)
        {
            return;
        }

        var enterState = typeof(AmbushRabbitEnemy).GetMethod(
            "EnterState",
            BindingFlags.Instance | BindingFlags.NonPublic);
        enterState?.Invoke(ambushRabbit, new object[] { AmbushRabbitEnemy.State.ActiveIdle, true });
    }

    private static Vector3 GetPosition(Component component)
    {
        return component != null ? component.transform.position : Vector3.zero;
    }

    private static float GetHorizontalDrift(Component component, Vector3 startPosition)
    {
        return component != null ? Mathf.Abs(component.transform.position.x - startPosition.x) : 0f;
    }
}
