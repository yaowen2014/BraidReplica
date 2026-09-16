using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Declares an opt-in, one-way collision rule from a time-controlled entity
/// to an <see cref="IgnoreTimeRewind"/> target. The rewind entity is a
/// read-only collision source: implementations may only apply a gameplay
/// effect to the supplied immune target and must not mutate their own
/// lifecycle, transform, physics, or rewind state.
/// </summary>
public interface IRewindToImmuneCollisionSource
{
    /// <summary>Adds active source colliders without allocating.</summary>
    void CollectRewindToImmuneCollisionColliders(List<Collider2D> destination);

    /// <summary>
    /// Applies this source's target-side effect to an immune collider after
    /// <see cref="TimeRewindManager"/> has validated a new overlap pair.
    /// </summary>
    void ApplyRewindToImmuneCollision(Collider2D immuneTarget);
}
