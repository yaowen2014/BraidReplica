using NUnit.Framework;

/// <summary>
/// Covers the lever-local availability rule shared by the interaction hint and the interaction
/// itself: a toggle lever is always usable, a one-shot lever only until it has been used (the hint
/// must disappear the moment it stops being interactable).
/// </summary>
public sealed class LeverSwitchInteractableTests
{
    [Test]
    public void ToggleLever_IsAlwaysInteractable()
    {
        Assert.IsTrue(LeverSwitch2D.IsInteractableFor(LeverSwitch2D.InteractionMode.Toggle, hasBeenUsed: false));
        Assert.IsTrue(
            LeverSwitch2D.IsInteractableFor(LeverSwitch2D.InteractionMode.Toggle, hasBeenUsed: true),
            "a toggle lever stays usable after being flipped");
    }

    [Test]
    public void OneShotLever_IsInteractableUntilItHasBeenUsed()
    {
        Assert.IsTrue(LeverSwitch2D.IsInteractableFor(LeverSwitch2D.InteractionMode.OneShot, hasBeenUsed: false));
        Assert.IsFalse(
            LeverSwitch2D.IsInteractableFor(LeverSwitch2D.InteractionMode.OneShot, hasBeenUsed: true),
            "a used one-shot lever must not offer a hint or accept input again");
    }
}
