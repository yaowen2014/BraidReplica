using System;
using UnityEngine;

public static class GroundConnectivity2D
{
    private const float MinGroundNormalY = 0.2f;
    private const float GroundNormalTolerance = 0.0001f;
    private const float VerticalVelocityTolerance = 0.01f;
    private const float SurfaceHeightTolerance = 0.01f;
    // Physics contacts can vary by a tiny amount between frames, but a contact
    // above the collider's feet is an overlap, not movement support.
    private const float BottomContactVerticalTolerance = 0.03f;
    // This helper is for discrete horizontal steps only. Continuous slopes must
    // remain under normal physics and slope-follow velocity control.
    private const float MinFlatStepSurfaceNormalY = 0.999f;

    public static float GetMinimumGroundNormalYForSlopeAngle(float maxSlopeAngle)
    {
        return Mathf.Cos(Mathf.Clamp(maxSlopeAngle, 0f, 89f) * Mathf.Deg2Rad);
    }

    public static bool IsWalkableGroundNormal(Vector2 surfaceNormal, float minimumGroundNormalY)
    {
        return IsWalkableGroundNormal(surfaceNormal.y, minimumGroundNormalY);
    }

    public static bool TryGetForwardGroundSurfaceNormal(
        Collider2D bodyCollider,
        float groundCheckDistance,
        float verticalConnectivityTolerance,
        float probeInset,
        int horizontalSign,
        float forwardProbeDistance,
        RaycastHit2D[] supportHits,
        out Vector2 surfaceNormal,
        Predicate<Collider2D> shouldIgnoreCollider = null)
    {
        surfaceNormal = Vector2.up;
        if (bodyCollider == null || horizontalSign == 0)
        {
            return false;
        }

        var bounds = bodyCollider.bounds;
        var sampleX = GetLeadingGroundSampleX(bodyCollider, horizontalSign, probeInset, forwardProbeDistance);
        var hitCount = RaycastSupportHits(
            bodyCollider,
            sampleX,
            groundCheckDistance,
            verticalConnectivityTolerance,
            probeInset,
            supportHits);
        var closestDistanceToFeet = float.PositiveInfinity;
        var foundGroundSurface = false;

        for (var i = 0; i < hitCount; i++)
        {
            var hit = supportHits[i];
            if ((shouldIgnoreCollider != null && shouldIgnoreCollider(hit.collider)) ||
                !IsWalkableGroundNormal(hit.normal.y, MinGroundNormalY))
            {
                continue;
            }

            var distanceToFeet = Mathf.Abs(bounds.min.y - hit.point.y);
            if (foundGroundSurface && distanceToFeet >= closestDistanceToFeet)
            {
                continue;
            }

            closestDistanceToFeet = distanceToFeet;
            surfaceNormal = hit.normal;
            foundGroundSurface = true;
        }

        return foundGroundSurface;
    }

    public static bool IsGrounded(
        Collider2D bodyCollider,
        float groundCheckDistance,
        RaycastHit2D[] groundHits,
        Predicate<Collider2D> shouldIgnoreCollider = null,
        float minimumGroundNormalY = MinGroundNormalY)
    {
        if (bodyCollider == null)
        {
            return false;
        }

        var hitCount = bodyCollider.Cast(Vector2.down, CreateContactFilter(), groundHits, groundCheckDistance);
        for (var i = 0; i < hitCount; i++)
        {
            var hit = groundHits[i];
            if (shouldIgnoreCollider != null && shouldIgnoreCollider(hit.collider))
            {
                continue;
            }

            if (IsWalkableGroundNormal(hit.normal.y, minimumGroundNormalY) &&
                IsContactAtOrBelowFeet(bodyCollider, hit.point.y, hit.normal))
            {
                return true;
            }
        }

        return false;
    }

    public static bool HasDirectGroundSupport(
        Rigidbody2D body,
        Collider2D bodyCollider,
        float groundCheckDistance,
        RaycastHit2D[] groundHits,
        ContactPoint2D[] groundContacts,
        Predicate<Collider2D> shouldIgnoreCollider = null,
        float minimumGroundNormalY = MinGroundNormalY)
    {
        return IsGrounded(bodyCollider, groundCheckDistance, groundHits, shouldIgnoreCollider, minimumGroundNormalY) ||
               HasBottomGroundContact(
                   body,
                   bodyCollider,
                   groundCheckDistance,
                   groundContacts,
                   shouldIgnoreCollider,
                   minimumGroundNormalY);
    }

    public static bool HasContinuousGroundSupport(
        Rigidbody2D body,
        Collider2D bodyCollider,
        float groundCheckDistance,
        float verticalConnectivityTolerance,
        float probeInset,
        bool hadGroundSupportLastFrame,
        int horizontalSign,
        float forwardProbeDistance,
        RaycastHit2D[] groundHits,
        RaycastHit2D[] supportHits,
        Predicate<Collider2D> shouldIgnoreCollider = null,
        float minimumGroundNormalY = MinGroundNormalY)
    {
        return HasContinuousGroundSupport(
            body,
            bodyCollider,
            groundCheckDistance,
            verticalConnectivityTolerance,
            probeInset,
            hadGroundSupportLastFrame,
            horizontalSign,
            forwardProbeDistance,
            groundHits,
            supportHits,
            shouldIgnoreCollider,
            minimumGroundNormalY,
            null);
    }

    public static bool HasContinuousGroundSupport(
        Rigidbody2D body,
        Collider2D bodyCollider,
        float groundCheckDistance,
        float verticalConnectivityTolerance,
        float probeInset,
        bool hadGroundSupportLastFrame,
        int horizontalSign,
        float forwardProbeDistance,
        RaycastHit2D[] groundHits,
        RaycastHit2D[] supportHits,
        Predicate<Collider2D> shouldIgnoreCollider,
        float minimumGroundNormalY,
        ContactPoint2D[] groundContacts)
    {
        if (HasDirectGroundSupport(
                body,
                bodyCollider,
                groundCheckDistance,
                groundHits,
                groundContacts,
                shouldIgnoreCollider,
                minimumGroundNormalY))
        {
            return true;
        }

        if (!hadGroundSupportLastFrame || verticalConnectivityTolerance <= 0f || body == null || bodyCollider == null)
        {
            return false;
        }

        if (body.linearVelocity.y > VerticalVelocityTolerance)
        {
            return false;
        }

        return TryGetForwardSupportSurfaceY(
                bodyCollider,
                bodyCollider.bounds.min.y,
                bodyCollider.bounds.min.y,
                GetLeadingGroundSampleX(bodyCollider, horizontalSign, probeInset, forwardProbeDistance),
                groundCheckDistance,
                verticalConnectivityTolerance,
                probeInset,
                supportHits,
                out var supportY,
                out _,
                out _,
                shouldIgnoreCollider,
                minimumGroundNormalY) &&
            bodyCollider.bounds.min.y - supportY <= verticalConnectivityTolerance + SurfaceHeightTolerance;
    }

    public static bool HasBottomGroundContact(
        Rigidbody2D body,
        Collider2D bodyCollider,
        float groundCheckDistance,
        ContactPoint2D[] groundContacts,
        Predicate<Collider2D> shouldIgnoreCollider,
        float minimumGroundNormalY)
    {
        return HasBottomGroundContact(
            body,
            bodyCollider,
            groundCheckDistance,
            groundContacts,
            shouldIgnoreCollider,
            minimumGroundNormalY,
            out _);
    }

    /// <summary>
    /// Returns whether there is a physical walkable contact at the collider's feet.
    /// <paramref name="isContactAtOrBelowFeet"/> is null when no walkable contact
    /// candidate exists, so callers can distinguish that case from a candidate that
    /// fails the feet-position check.
    /// </summary>
    public static bool HasBottomGroundContact(
        Rigidbody2D body,
        Collider2D bodyCollider,
        float groundCheckDistance,
        ContactPoint2D[] groundContacts,
        Predicate<Collider2D> shouldIgnoreCollider,
        float minimumGroundNormalY,
        out bool? isContactAtOrBelowFeet)
    {
        isContactAtOrBelowFeet = null;
        if (!TryGetWalkableGroundContact(
                body,
                bodyCollider,
                groundContacts,
                shouldIgnoreCollider,
                minimumGroundNormalY,
                out var groundContact))
        {
            return false;
        }

        isContactAtOrBelowFeet = IsContactAtOrBelowFeet(
            bodyCollider,
            groundContact.point.y,
            GetContactNormalTowardsBody(groundContact, bodyCollider));
        return isContactAtOrBelowFeet.Value;
    }

    /// <summary>
    /// Returns the lowest physical contact that passes the same collider and normal
    /// filters as ground support. The contact can still be rejected by the separate
    /// feet-position tolerance used by <see cref="HasBottomGroundContact"/>.
    /// </summary>
    public static bool TryGetWalkableGroundContact(
        Rigidbody2D body,
        Collider2D bodyCollider,
        ContactPoint2D[] groundContacts,
        Predicate<Collider2D> shouldIgnoreCollider,
        float minimumGroundNormalY,
        out ContactPoint2D groundContact)
    {
        groundContact = default;
        if (body == null || bodyCollider == null || groundContacts == null)
        {
            return false;
        }

        var contactCount = body.GetContacts(CreateContactFilter(), groundContacts);
        var foundContact = false;
        var lowestPointY = float.PositiveInfinity;
        for (var i = 0; i < contactCount; i++)
        {
            var contact = groundContacts[i];
            var otherCollider = GetOtherContactCollider(contact, bodyCollider);
            var normalTowardsBody = GetContactNormalTowardsBody(contact, bodyCollider);
            if (otherCollider == null ||
                (shouldIgnoreCollider != null && shouldIgnoreCollider(otherCollider)) ||
                // A one-way platform can still report an underside contact while the
                // body is travelling upward through it. Only a normal pointing up
                // toward the body represents a surface that can support movement.
                !IsWalkableGroundNormal(normalTowardsBody.y, minimumGroundNormalY) ||
                contact.point.y >= lowestPointY)
            {
                continue;
            }

            groundContact = contact;
            lowestPointY = contact.point.y;
            foundContact = true;
        }

        return foundContact;
    }

    public static bool TryTraverseConnectedStepAhead(
        Rigidbody2D body,
        Collider2D bodyCollider,
        float groundCheckDistance,
        float verticalConnectivityTolerance,
        float probeInset,
        int horizontalSign,
        float forwardProbeDistance,
        RaycastHit2D[] supportHits,
        Predicate<Collider2D> shouldIgnoreCollider = null)
    {
        if (verticalConnectivityTolerance <= 0f || body == null || bodyCollider == null || horizontalSign == 0)
        {
            return false;
        }

        if (!TryGetCurrentSupportSurfaceY(
                bodyCollider,
                groundCheckDistance,
                verticalConnectivityTolerance,
                probeInset,
                horizontalSign,
                forwardProbeDistance,
                supportHits,
                out var currentSupportY,
                out var currentSupportNormal,
                out _,
                shouldIgnoreCollider,
                MinGroundNormalY) ||
            !TryGetForwardSupportSurfaceY(
                bodyCollider,
                bodyCollider.bounds.min.y,
                currentSupportY,
                GetLeadingGroundSampleX(bodyCollider, horizontalSign, probeInset, forwardProbeDistance),
                groundCheckDistance,
                verticalConnectivityTolerance,
                probeInset,
                supportHits,
                out var targetSupportY,
                out var targetSupportNormal,
                out _,
                shouldIgnoreCollider,
                MinGroundNormalY))
        {
            return false;
        }

        var climbHeight = targetSupportY - currentSupportY;
        if (climbHeight <= SurfaceHeightTolerance || climbHeight > verticalConnectivityTolerance + SurfaceHeightTolerance)
        {
            return false;
        }

        if (!IsFlatStepSurface(currentSupportNormal) || !IsFlatStepSurface(targetSupportNormal))
        {
            return false;
        }

        body.position += Vector2.up * climbHeight;
        return true;
    }

    public static bool HasConnectedGroundAhead(
        Collider2D bodyCollider,
        float groundCheckDistance,
        float verticalConnectivityTolerance,
        float probeInset,
        int horizontalSign,
        float forwardProbeDistance,
        RaycastHit2D[] supportHits,
        Predicate<Collider2D> shouldIgnoreCollider = null,
        float minimumGroundNormalY = MinGroundNormalY)
    {
        if (bodyCollider == null || verticalConnectivityTolerance < 0f || horizontalSign == 0)
        {
            return false;
        }

        if (!TryGetCurrentSupportSurfaceY(
                bodyCollider,
                groundCheckDistance,
                verticalConnectivityTolerance,
                probeInset,
                horizontalSign,
                forwardProbeDistance,
                supportHits,
                out var currentSupportY,
                out var currentSupportNormal,
                out var currentSupportCollider,
                shouldIgnoreCollider,
                minimumGroundNormalY) ||
            !TryGetForwardSupportSurfaceY(
                bodyCollider,
                bodyCollider.bounds.min.y,
                currentSupportY,
                GetLeadingGroundSampleX(bodyCollider, horizontalSign, probeInset, forwardProbeDistance),
                groundCheckDistance,
                verticalConnectivityTolerance,
                probeInset,
                supportHits,
                out var targetSupportY,
                out var targetSupportNormal,
                out var targetSupportCollider,
                shouldIgnoreCollider,
                minimumGroundNormalY))
        {
            return false;
        }

        var supportDelta = targetSupportY - currentSupportY;
        if (supportDelta >= -verticalConnectivityTolerance - SurfaceHeightTolerance &&
            supportDelta <= verticalConnectivityTolerance + SurfaceHeightTolerance)
        {
            return true;
        }

        // A leading probe on a continuous slope is naturally higher or lower
        // than the probe below the body. Do not mistake that expected height
        // change for a platform edge when both samples resolve to the same
        // walkable terrain collider.
        return currentSupportCollider != null &&
            currentSupportCollider == targetSupportCollider &&
            IsWalkableGroundNormal(currentSupportNormal.y, minimumGroundNormalY) &&
            IsWalkableGroundNormal(targetSupportNormal.y, minimumGroundNormalY) &&
            (Mathf.Abs(currentSupportNormal.x) > GroundNormalTolerance ||
             Mathf.Abs(targetSupportNormal.x) > GroundNormalTolerance);
    }

    public static bool HasWalkableSlopeAhead(
        Collider2D bodyCollider,
        float groundCheckDistance,
        float probeInset,
        int horizontalSign,
        float forwardProbeDistance,
        float maximumSlopeAngle,
        RaycastHit2D[] supportHits,
        Predicate<Collider2D> shouldIgnoreCollider = null,
        float minimumGroundNormalY = MinGroundNormalY)
    {
        if (bodyCollider == null || horizontalSign == 0 || supportHits == null)
        {
            return false;
        }

        var bounds = bodyCollider.bounds;
        var leadingProbeDistance = bounds.extents.x + Mathf.Max(probeInset, forwardProbeDistance);
        var maximumSlopeHeightDelta = leadingProbeDistance * Mathf.Tan(
            Mathf.Clamp(maximumSlopeAngle, 0f, 89f) * Mathf.Deg2Rad);
        var origin = new Vector2(
            GetLeadingGroundSampleX(bodyCollider, horizontalSign, probeInset, forwardProbeDistance),
            bounds.max.y + probeInset);
        var rayDistance = bounds.size.y + groundCheckDistance + maximumSlopeHeightDelta + probeInset;
        var hitCount = Physics2D.Raycast(origin, Vector2.down, CreateContactFilter(), supportHits, rayDistance);

        for (var i = 0; i < hitCount; i++)
        {
            var hit = supportHits[i];
            if ((shouldIgnoreCollider != null && shouldIgnoreCollider(hit.collider)) ||
                !IsWalkableGroundNormal(hit.normal.y, minimumGroundNormalY) ||
                Mathf.Abs(hit.normal.x) <= GroundNormalTolerance ||
                Mathf.Abs(bounds.min.y - hit.point.y) > maximumSlopeHeightDelta + SurfaceHeightTolerance)
            {
                continue;
            }

            return true;
        }

        return false;
    }

    private static bool TryGetCurrentSupportSurfaceY(
        Collider2D bodyCollider,
        float groundCheckDistance,
        float verticalConnectivityTolerance,
        float probeInset,
        int horizontalSign,
        float forwardProbeDistance,
        RaycastHit2D[] supportHits,
        out float supportY,
        out Vector2 supportNormal,
        out Collider2D supportCollider,
        Predicate<Collider2D> shouldIgnoreCollider,
        float minimumGroundNormalY)
    {
        supportY = 0f;
        supportNormal = Vector2.up;
        supportCollider = null;
        if (bodyCollider == null)
        {
            return false;
        }

        var bounds = bodyCollider.bounds;
        if (TryGetCurrentSupportSurfaceYAtSample(
                bodyCollider,
                bounds.min.y,
                bounds.center.x,
                groundCheckDistance,
                verticalConnectivityTolerance,
                probeInset,
                supportHits,
                out supportY,
                out supportNormal,
                out supportCollider,
                shouldIgnoreCollider,
                minimumGroundNormalY))
        {
            return true;
        }

        return TryGetCurrentSupportSurfaceYAtSample(
            bodyCollider,
            bounds.min.y,
            GetLeadingGroundSampleX(bodyCollider, horizontalSign, probeInset, forwardProbeDistance),
            groundCheckDistance,
            verticalConnectivityTolerance,
            probeInset,
            supportHits,
            out supportY,
            out supportNormal,
            out supportCollider,
            shouldIgnoreCollider,
            minimumGroundNormalY);
    }

    private static bool TryGetCurrentSupportSurfaceYAtSample(
        Collider2D bodyCollider,
        float bodyBottomY,
        float sampleX,
        float groundCheckDistance,
        float verticalConnectivityTolerance,
        float probeInset,
        RaycastHit2D[] supportHits,
        out float supportY,
        out Vector2 supportNormal,
        out Collider2D supportCollider,
        Predicate<Collider2D> shouldIgnoreCollider,
        float minimumGroundNormalY)
    {
        supportY = 0f;
        supportNormal = Vector2.up;
        supportCollider = null;
        if (bodyCollider == null)
        {
            return false;
        }

        var hitCount = RaycastSupportHits(bodyCollider, sampleX, groundCheckDistance, verticalConnectivityTolerance, probeInset, supportHits);
        var foundSupportBelowFeet = false;
        var bestBelowFeetY = float.NegativeInfinity;
        var bestBelowFeetNormal = Vector2.up;
        Collider2D bestBelowFeetCollider = null;
        var fallbackClosestDelta = float.PositiveInfinity;
        var fallbackSupportY = 0f;
        var fallbackSupportNormal = Vector2.up;
        Collider2D fallbackSupportCollider = null;

        for (var i = 0; i < hitCount; i++)
        {
            var hit = supportHits[i];
            if (shouldIgnoreCollider != null && shouldIgnoreCollider(hit.collider))
            {
                continue;
            }

            if (!IsWalkableGroundNormal(hit.normal.y, minimumGroundNormalY))
            {
                continue;
            }

            var candidateY = hit.point.y;
            var deltaToFeet = bodyBottomY - candidateY;
            if (deltaToFeet >= -SurfaceHeightTolerance)
            {
                if (!foundSupportBelowFeet || candidateY > bestBelowFeetY)
                {
                    bestBelowFeetY = candidateY;
                    bestBelowFeetNormal = hit.normal;
                    bestBelowFeetCollider = hit.collider;
                    foundSupportBelowFeet = true;
                }
            }

            var absDeltaToFeet = Mathf.Abs(deltaToFeet);
            if (absDeltaToFeet < fallbackClosestDelta)
            {
                fallbackClosestDelta = absDeltaToFeet;
                fallbackSupportY = candidateY;
                fallbackSupportNormal = hit.normal;
                fallbackSupportCollider = hit.collider;
            }
        }

        if (foundSupportBelowFeet)
        {
            supportY = bestBelowFeetY;
            supportNormal = bestBelowFeetNormal;
            supportCollider = bestBelowFeetCollider;
            return true;
        }

        if (fallbackClosestDelta < float.PositiveInfinity)
        {
            supportY = fallbackSupportY;
            supportNormal = fallbackSupportNormal;
            supportCollider = fallbackSupportCollider;
            return true;
        }

        return false;
    }

    private static bool TryGetForwardSupportSurfaceY(
        Collider2D bodyCollider,
        float bodyBottomY,
        float currentSupportY,
        float sampleX,
        float groundCheckDistance,
        float verticalConnectivityTolerance,
        float probeInset,
        RaycastHit2D[] supportHits,
        out float supportY,
        out Vector2 supportNormal,
        out Collider2D supportCollider,
        Predicate<Collider2D> shouldIgnoreCollider,
        float minimumGroundNormalY)
    {
        supportY = 0f;
        supportNormal = Vector2.up;
        supportCollider = null;
        if (bodyCollider == null)
        {
            return false;
        }

        var hitCount = RaycastSupportHits(bodyCollider, sampleX, groundCheckDistance, verticalConnectivityTolerance, probeInset, supportHits);
        var foundHigherSupport = false;
        var bestHigherDelta = float.PositiveInfinity;
        var bestHigherY = 0f;
        var bestHigherNormal = Vector2.up;
        Collider2D bestHigherCollider = null;
        var foundLowerOrEqualSupport = false;
        var bestLowerDelta = float.PositiveInfinity;
        var bestLowerY = 0f;
        var bestLowerNormal = Vector2.up;
        Collider2D bestLowerCollider = null;
        var foundClosestToFeet = false;
        var closestToFeetDelta = float.PositiveInfinity;
        var closestToFeetY = 0f;
        var closestToFeetNormal = Vector2.up;
        Collider2D closestToFeetCollider = null;

        for (var i = 0; i < hitCount; i++)
        {
            var hit = supportHits[i];
            if (shouldIgnoreCollider != null && shouldIgnoreCollider(hit.collider))
            {
                continue;
            }

            if (!IsWalkableGroundNormal(hit.normal.y, minimumGroundNormalY))
            {
                continue;
            }

            var candidateY = hit.point.y;
            var supportDelta = candidateY - currentSupportY;
            if (supportDelta > SurfaceHeightTolerance && supportDelta <= verticalConnectivityTolerance + SurfaceHeightTolerance)
            {
                if (!foundHigherSupport || supportDelta < bestHigherDelta)
                {
                    foundHigherSupport = true;
                    bestHigherDelta = supportDelta;
                    bestHigherY = candidateY;
                    bestHigherNormal = hit.normal;
                    bestHigherCollider = hit.collider;
                }
            }
            else if (supportDelta >= -verticalConnectivityTolerance - SurfaceHeightTolerance &&
                supportDelta <= SurfaceHeightTolerance)
            {
                var lowerDelta = Mathf.Abs(supportDelta);
                if (!foundLowerOrEqualSupport || lowerDelta < bestLowerDelta || (Mathf.Approximately(lowerDelta, bestLowerDelta) && candidateY > bestLowerY))
                {
                    foundLowerOrEqualSupport = true;
                    bestLowerDelta = lowerDelta;
                    bestLowerY = candidateY;
                    bestLowerNormal = hit.normal;
                    bestLowerCollider = hit.collider;
                }
            }

            var deltaToFeet = Mathf.Abs(bodyBottomY - candidateY);
            if (!foundClosestToFeet || deltaToFeet < closestToFeetDelta)
            {
                foundClosestToFeet = true;
                closestToFeetDelta = deltaToFeet;
                closestToFeetY = candidateY;
                closestToFeetNormal = hit.normal;
                closestToFeetCollider = hit.collider;
            }
        }

        if (foundHigherSupport)
        {
            supportY = bestHigherY;
            supportNormal = bestHigherNormal;
            supportCollider = bestHigherCollider;
            return true;
        }

        if (foundLowerOrEqualSupport)
        {
            supportY = bestLowerY;
            supportNormal = bestLowerNormal;
            supportCollider = bestLowerCollider;
            return true;
        }

        if (foundClosestToFeet)
        {
            supportY = closestToFeetY;
            supportNormal = closestToFeetNormal;
            supportCollider = closestToFeetCollider;
            return true;
        }

        return false;
    }

    private static int RaycastSupportHits(
        Collider2D bodyCollider,
        float sampleX,
        float groundCheckDistance,
        float verticalConnectivityTolerance,
        float probeInset,
        RaycastHit2D[] supportHits)
    {
        if (bodyCollider == null)
        {
            return 0;
        }

        var bounds = bodyCollider.bounds;
        var origin = new Vector2(sampleX, bounds.max.y + probeInset);
        var rayDistance = bounds.size.y + Mathf.Max(groundCheckDistance, verticalConnectivityTolerance) + probeInset;
        return Physics2D.Raycast(origin, Vector2.down, CreateContactFilter(), supportHits, rayDistance);
    }

    private static Collider2D GetOtherContactCollider(ContactPoint2D contact, Collider2D bodyCollider)
    {
        if (contact.collider == bodyCollider)
        {
            return contact.otherCollider;
        }

        if (contact.otherCollider == bodyCollider)
        {
            return contact.collider;
        }

        return null;
    }

    private static Vector2 GetContactNormalTowardsBody(ContactPoint2D contact, Collider2D bodyCollider)
    {
        if (contact.collider == bodyCollider)
        {
            return -contact.normal;
        }

        if (contact.otherCollider == bodyCollider)
        {
            return contact.normal;
        }

        return Vector2.zero;
    }

    private static bool IsContactAtOrBelowFeet(Collider2D bodyCollider, float contactPointY, Vector2 normalTowardsBody)
    {
        if (bodyCollider == null)
        {
            return false;
        }

        var normalY = Mathf.Clamp01(normalTowardsBody.y);
        // A capsule touching a slope makes contact above its global lowest point.
        // Its horizontal extent is the world-space radius, and r * (1 - normal.y)
        // is the corresponding geometric Y offset. The base tolerance absorbs the
        // small separation variation reported by Physics2D on flat ground.
        var slopeContactOffset = bodyCollider.bounds.extents.x * (1f - normalY);
        var maximumContactY = bodyCollider.bounds.min.y + BottomContactVerticalTolerance + slopeContactOffset;
        return contactPointY <= maximumContactY;
    }

    private static bool IsFlatStepSurface(Vector2 surfaceNormal)
    {
        return surfaceNormal.y >= MinFlatStepSurfaceNormalY;
    }

    public static bool IsWalkableGroundNormal(float normalY, float minimumGroundNormalY)
    {
        return normalY >= minimumGroundNormalY - GroundNormalTolerance;
    }

    private static float GetLeadingGroundSampleX(Collider2D bodyCollider, int horizontalSign, float probeInset, float forwardProbeDistance)
    {
        var bounds = bodyCollider.bounds;
        var extraDistance = Mathf.Max(probeInset, forwardProbeDistance);
        if (horizontalSign > 0)
        {
            return bounds.max.x + extraDistance;
        }

        if (horizontalSign < 0)
        {
            return bounds.min.x - extraDistance;
        }

        return bounds.center.x;
    }

    private static ContactFilter2D CreateContactFilter()
    {
        return new ContactFilter2D
        {
            useTriggers = false
        };
    }
}
