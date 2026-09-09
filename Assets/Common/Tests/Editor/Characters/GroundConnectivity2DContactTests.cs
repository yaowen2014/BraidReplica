using NUnit.Framework;
using UnityEngine;

public sealed class GroundConnectivity2DContactTests
{
    [Test]
    public void WalkableContactQueryReturnsLowestFilteredGroundContact()
    {
        var ground = new GameObject("Ground");
        var player = new GameObject("Player");
        var originalSimulationMode = Physics2D.simulationMode;

        try
        {
            Physics2D.simulationMode = SimulationMode2D.Script;

            var groundCollider = ground.AddComponent<BoxCollider2D>();
            groundCollider.size = new Vector2(4f, 1f);
            ground.transform.position = new Vector2(0f, -0.5f);

            var body = player.AddComponent<Rigidbody2D>();
            body.gravityScale = 0f;
            var playerCollider = player.AddComponent<BoxCollider2D>();
            playerCollider.size = Vector2.one;
            player.transform.position = new Vector2(0f, 0.49f);

            Physics2D.SyncTransforms();
            Physics2D.Simulate(Time.fixedDeltaTime);

            var found = GroundConnectivity2D.TryGetWalkableGroundContact(
                body,
                playerCollider,
                new ContactPoint2D[4],
                null,
                GroundConnectivity2D.GetMinimumGroundNormalYForSlopeAngle(50f),
                out var contact);

            Assert.That(found, Is.True);
            Assert.That(contact.collider == groundCollider || contact.otherCollider == groundCollider, Is.True);
            Assert.That(Mathf.Abs(contact.normal.y), Is.GreaterThan(0.64f));
        }
        finally
        {
            Physics2D.simulationMode = originalSimulationMode;
            Object.DestroyImmediate(player);
            Object.DestroyImmediate(ground);
        }
    }

    [Test]
    public void BottomGroundContactDiagnosticsReturnFeetCheckForWalkableContact()
    {
        var ground = new GameObject("Ground");
        var player = new GameObject("Player");
        var originalSimulationMode = Physics2D.simulationMode;

        try
        {
            Physics2D.simulationMode = SimulationMode2D.Script;

            var groundCollider = ground.AddComponent<BoxCollider2D>();
            groundCollider.size = new Vector2(4f, 1f);
            ground.transform.position = new Vector2(0f, -0.5f);

            var body = player.AddComponent<Rigidbody2D>();
            body.gravityScale = 0f;
            var playerCollider = player.AddComponent<BoxCollider2D>();
            playerCollider.size = Vector2.one;
            player.transform.position = new Vector2(0f, 0.49f);

            Physics2D.SyncTransforms();
            Physics2D.Simulate(Time.fixedDeltaTime);

            var hasBottomGroundContact = GroundConnectivity2D.HasBottomGroundContact(
                body,
                playerCollider,
                0.12f,
                new ContactPoint2D[4],
                null,
                GroundConnectivity2D.GetMinimumGroundNormalYForSlopeAngle(50f),
                out var isContactAtOrBelowFeet);

            Assert.That(hasBottomGroundContact, Is.True);
            Assert.That(isContactAtOrBelowFeet, Is.True);
        }
        finally
        {
            Physics2D.simulationMode = originalSimulationMode;
            Object.DestroyImmediate(player);
            Object.DestroyImmediate(ground);
        }
    }

    [Test]
    public void GroundedCastAcceptsCapsuleContactOnWalkableSlope()
    {
        var ground = new GameObject("Walkable Slope");
        var player = new GameObject("Capsule Player");
        var originalSimulationMode = Physics2D.simulationMode;

        try
        {
            Physics2D.simulationMode = SimulationMode2D.Script;

            var groundCollider = ground.AddComponent<BoxCollider2D>();
            groundCollider.size = new Vector2(100f, 1f);
            ground.transform.position = new Vector2(0f, -1f);
            ground.transform.rotation = Quaternion.Euler(0f, 0f, -21.763f);

            var body = player.AddComponent<Rigidbody2D>();
            body.gravityScale = 1f;
            var playerCollider = player.AddComponent<CapsuleCollider2D>();
            playerCollider.size = new Vector2(0.36f, 0.84f);
            player.transform.position = new Vector2(0f, 2f);

            Physics2D.SyncTransforms();
            for (var i = 0; i < 100; i++)
            {
                Physics2D.Simulate(Time.fixedDeltaTime);
            }

            var grounded = GroundConnectivity2D.IsGrounded(
                playerCollider,
                0.12f,
                new RaycastHit2D[4],
                null,
                GroundConnectivity2D.GetMinimumGroundNormalYForSlopeAngle(50f));

            Assert.That(grounded, Is.True);
        }
        finally
        {
            Physics2D.simulationMode = originalSimulationMode;
            Object.DestroyImmediate(player);
            Object.DestroyImmediate(ground);
        }
    }
}
