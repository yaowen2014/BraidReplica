using System;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody2D))]
public sealed class CollisionProbe2D : MonoBehaviour
{
    public static event Action<CollisionProbe2D, Collision2D> CollisionEntered;

    private Rigidbody2D body;
    private Vector2 lastVelocity;
    private float lastAngularVelocity;

    public Rigidbody2D Body => body;
    public Vector2 LastVelocity => lastVelocity;
    public float LastAngularVelocity => lastAngularVelocity;

    private void Awake()
    {
        body = GetComponent<Rigidbody2D>();
    }

    private void FixedUpdate()
    {
        if (body == null)
        {
            body = GetComponent<Rigidbody2D>();
        }

        if (body == null)
        {
            return;
        }

        lastVelocity = body.linearVelocity;
        lastAngularVelocity = body.angularVelocity;
    }

    private void OnCollisionEnter2D(Collision2D collision)
    {
        if (body == null)
        {
            body = GetComponent<Rigidbody2D>();
        }

        var otherBody = collision.rigidbody;
        var hasContact = collision.contactCount > 0;
        var contact = hasContact ? collision.GetContact(0) : default;
        var testId = TestRunner2D.ActiveTestId;
        var testName = TestRunner2D.ActiveTestName;

        Debug.Log(
            $"[CollisionProbe2D] testId={testId} testName={testName} self={name}\n" +
            $"Fixed Timestep: {Time.fixedDeltaTime}\n" +
            $"Self previous velocity: {lastVelocity}\n" +
            $"Self current velocity: {(body != null ? body.linearVelocity.ToString() : "No Rigidbody2D")}\n" +
            $"Self previous angular velocity: {lastAngularVelocity}\n" +
            $"Self current angular velocity: {(body != null ? body.angularVelocity.ToString() : "No Rigidbody2D")}\n" +
            $"Other: {collision.gameObject.name}\n" +
            $"Other velocity: {(otherBody != null ? otherBody.linearVelocity.ToString() : "No Rigidbody2D")}\n" +
            $"Other angular velocity: {(otherBody != null ? otherBody.angularVelocity.ToString() : "No Rigidbody2D")}\n" +
            $"Relative velocity: {collision.relativeVelocity}\n" +
            $"Contact point: {(hasContact ? contact.point.ToString() : "No Contact")}\n" +
            $"Contact normal: {(hasContact ? contact.normal.ToString() : "No Contact")}\n" +
            $"Contact count: {collision.contactCount}",
            gameObject);

        CollisionEntered?.Invoke(this, collision);
    }
}
