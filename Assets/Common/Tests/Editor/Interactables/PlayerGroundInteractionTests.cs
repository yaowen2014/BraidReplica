using NUnit.Framework;

/// <summary>
/// Covers the shared ground-interaction rule. It is the single source of truth for every W-key
/// interactable that requires the player to be standing (level door, lever switch), so its truth
/// table is the contract that keeps them from drifting apart.
/// </summary>
public sealed class PlayerGroundInteractionTests
{
    [Test]
    public void GroundedLivingPlayerOutsideTimeControl_IsAllowed()
    {
        Assert.IsTrue(PlayerGroundInteraction.IsAllowed(isDead: false, isGrounded: true, isTimeControlActive: false));
    }

    [Test]
    public void AirbornePlayer_IsNotAllowed()
    {
        Assert.IsFalse(
            PlayerGroundInteraction.IsAllowed(isDead: false, isGrounded: false, isTimeControlActive: false),
            "the reported defect class: pressing W mid-air must not drive a ground interaction");
    }

    [Test]
    public void DeadOrInTimeControl_IsNotAllowed()
    {
        Assert.IsFalse(
            PlayerGroundInteraction.IsAllowed(isDead: true, isGrounded: true, isTimeControlActive: false),
            "dead");
        Assert.IsFalse(
            PlayerGroundInteraction.IsAllowed(isDead: false, isGrounded: true, isTimeControlActive: true),
            "rewind or death freeze active");
    }

    [Test]
    public void EveryBlockerTogether_IsNotAllowed()
    {
        Assert.IsFalse(PlayerGroundInteraction.IsAllowed(isDead: true, isGrounded: false, isTimeControlActive: true));
    }

    [Test]
    public void NullPlayer_IsNotAllowed()
    {
        Assert.IsFalse(PlayerGroundInteraction.IsAllowed(player: null));
    }
}
