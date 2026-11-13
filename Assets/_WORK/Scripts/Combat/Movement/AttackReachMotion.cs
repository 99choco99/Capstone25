using UnityEngine;

public sealed class AttackReachMotion
{
    private float contactGap;
    private int contactHitGroup;
    private Vector3 approachDirection;
    private float referenceGap;
    private float maximumGap;
    private float remainingDistance;

    public Transform Target { get; private set; }
    public Transform ContactTarget { get; private set; }
    public Transform TrackedTarget => Target != null ? Target : ContactTarget;

    //================================== 보정 준비 =================================

    public bool CanBegin(
        Vector3 sourcePosition,
        Transform target,
        int hitGroup,
        float startRange,
        float maxExtraDistance,
        float fallbackGap = 0f) =>
        GetReachStart(sourcePosition, target, hitGroup, startRange, maxExtraDistance, fallbackGap).HasValue;

    public void Begin(
        Vector3 sourcePosition,
        Transform target,
        int hitGroup,
        float startRange,
        float maxExtraDistance,
        bool preserveContact = false,
        float fallbackGap = 0f)
    {
        Stop();
        var start = GetReachStart(sourcePosition, target, hitGroup, startRange, maxExtraDistance, fallbackGap);
        if (start.HasValue)
        {
            var (direction, gap, limit) = start.Value;
            remainingDistance = maxExtraDistance;
            Target = target;
            referenceGap = gap;
            maximumGap = limit;
            approachDirection = direction.normalized;
        }
        if (!preserveContact)
            ContactTarget = null;
    }

    private (Vector3 Direction, float Gap, float Limit)? GetReachStart(
        Vector3 sourcePosition,
        Transform target,
        int hitGroup,
        float startRange,
        float maxExtraDistance,
        float fallbackGap)
    {
        float gap = HasContact(target, hitGroup) ? contactGap : fallbackGap;
        if (target == null || !(gap > 0f) || maxExtraDistance <= 0f)
            return null;

        Vector3 direction = target.position - sourcePosition;
        direction.y = 0f;
        float limit = (startRange > 0f ? startRange : gap) + maxExtraDistance;
        return direction.magnitude <= limit ? (direction, gap, limit) : null;
    }

    //================================== 프레임 보정 =================================

    public Vector3 Apply(Vector3 deltaPosition, Vector3 sourcePosition, float corridorWidth, float maxForwardMultiplier)
    {
        if (Target == null || remainingDistance <= 0f)
            return deltaPosition;

        Vector3 direction = Target.position - sourcePosition;
        direction.y = 0f;
        float currentGap = direction.magnitude;
        if (IsOutsideReachCorridor(direction, currentGap, maximumGap, corridorWidth))
        {
            Clear();
            return deltaPosition;
        }
        if (currentGap <= referenceGap)
            return deltaPosition;

        direction /= currentGap;
        float forwardDistance = Vector3.Dot(deltaPosition, direction);
        if (forwardDistance <= 0f)
            return deltaPosition;

        float missingDistance = Mathf.Max(0f, currentGap - referenceGap - forwardDistance);
        float maxExtraDistanceThisFrame = forwardDistance * Mathf.Max(0f, maxForwardMultiplier - 1f);
        float extraDistance = Mathf.Min(remainingDistance, Mathf.Min(missingDistance, maxExtraDistanceThisFrame));
        remainingDistance -= extraDistance;
        return deltaPosition + direction * extraDistance;
    }

    private bool IsOutsideReachCorridor(Vector3 direction, float currentGap, float maximumDistance, float corridorWidth)
    {
        return currentGap > maximumDistance || Vector3.Dot(direction, approachDirection) <= 0f
            || Vector3.ProjectOnPlane(direction, approachDirection).magnitude > corridorWidth;
    }

    //================================== 접촉 기록 =================================

    public void RecordContact(Vector3 sourcePosition, Transform target, float gap, int hitGroup)
    {
        Stop();
        ContactTarget = target;
        contactGap = gap;
        contactHitGroup = hitGroup;
        if (target != null)
        {
            Vector3 direction = target.position - sourcePosition;
            direction.y = 0f;
            approachDirection = direction.normalized;
        }
    }

    public bool HasContact(Transform target, int hitGroup)
    {
        return target != null
            && ContactTarget == target
            && contactHitGroup == hitGroup
            && contactGap > 0f;
    }

    public bool ValidateContact(Vector3 sourcePosition, float corridorWidth, float maxExtraDistance)
    {
        if (ContactTarget == null)
            return true;

        Vector3 direction = ContactTarget.position - sourcePosition;
        direction.y = 0f;
        return !IsOutsideReachCorridor(direction, direction.magnitude, contactGap + maxExtraDistance, corridorWidth);
    }

    //================================== 보정 및 기록 정리 =================================

    public void Stop()
    {
        Target = null;
        remainingDistance = 0f;
        maximumGap = 0f;
    }

    public void Clear()
    {
        Stop();
        ContactTarget = null;
    }
}
