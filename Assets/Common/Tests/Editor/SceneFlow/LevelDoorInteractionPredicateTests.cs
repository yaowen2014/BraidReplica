using NUnit.Framework;

/// <summary>
/// Covers the shared door eligibility rule. It is the single source of truth for both the W trigger
/// in <see cref="LevelDoor"/> and the door hint in <c>InteractHintService</c>, so its truth table is
/// the contract that keeps the two from drifting apart.
/// </summary>
public sealed class LevelDoorInteractionPredicateTests
{
    [Test]
    public void GroundedLivingPlayerOutsideTimeControl_CanEnter()
    {
        Assert.IsTrue(
            LevelDoor.CanPlayerEnterDoor(isDead: false, isGrounded: true, isTransitioning: false, isTimeControlActive: false));
    }

    [Test]
    public void AirbornePlayer_CannotEnter()
    {
        Assert.IsFalse(
            LevelDoor.CanPlayerEnterDoor(isDead: false, isGrounded: false, isTransitioning: false, isTimeControlActive: false),
            "the reported defect: pressing W mid-air must not enter a door");
    }

    [Test]
    public void DeadTransitioningOrInTimeControl_CannotEnter()
    {
        Assert.IsFalse(
            LevelDoor.CanPlayerEnterDoor(isDead: true, isGrounded: true, isTransitioning: false, isTimeControlActive: false),
            "dead");
        Assert.IsFalse(
            LevelDoor.CanPlayerEnterDoor(isDead: false, isGrounded: true, isTransitioning: true, isTimeControlActive: false),
            "level transition in progress");
        Assert.IsFalse(
            LevelDoor.CanPlayerEnterDoor(isDead: false, isGrounded: true, isTransitioning: false, isTimeControlActive: true),
            "rewind or death freeze active");
    }

    [Test]
    public void EveryBlockerTogether_CannotEnter()
    {
        Assert.IsFalse(
            LevelDoor.CanPlayerEnterDoor(isDead: true, isGrounded: false, isTransitioning: true, isTimeControlActive: true));
    }
}
