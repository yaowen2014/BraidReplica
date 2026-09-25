/// <summary>
/// Shared eligibility rule for world interactions that require the player to be standing on the
/// ground: the level door trigger and the lever switch both use it, so the rule cannot drift between
/// interactables again. "A level transition is in progress" is door specific and stays in
/// <see cref="LevelDoor"/>.
/// </summary>
public static class PlayerGroundInteraction
{
    /// <summary>
    /// Pure form of the rule, so the truth table can be unit tested without scene objects:
    /// a dead or airborne player, or one under time control (rewind / death freeze), cannot interact.
    /// </summary>
    public static bool IsAllowed(bool isDead, bool isGrounded, bool isTimeControlActive)
    {
        return !isDead && isGrounded && !isTimeControlActive;
    }

    /// <summary>Gathers the current state from the player and the time controller.</summary>
    public static bool IsAllowed(PlayerController player)
    {
        if (player == null)
        {
            return false;
        }

        var manager = TimeRewindManager.Instance;
        return IsAllowed(player.IsDead, player.IsGrounded, manager != null && manager.IsTimeControlActive);
    }
}
