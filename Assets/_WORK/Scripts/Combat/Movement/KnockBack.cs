using UnityEngine;

/// <summary>
///넉백 이동에 필요한 최종 거리와 시간
/// </summary>
public readonly struct KnockbackSpec
{
    public float Distance { get; }
    public float Duration { get; }
    public AnimationCurve MovementCurve { get; }

    public KnockbackSpec(float distance, float duration, AnimationCurve movementCurve = null)
    {
        Distance = Mathf.Max(0f, distance);
        Duration = Mathf.Max(0f, duration);
        MovementCurve = movementCurve;
    }

    // 반동으로 양쪽이 함께 밀리면 원래 비율을 유지하면서 합계만 제한합니다.
    public KnockbackSpec LimitDistance(float limit, float otherDistance = 0f)
    {
        float combined = (Duration > 0f ? Distance : 0f) + otherDistance;
        return limit > 0f && combined > limit
            ? new KnockbackSpec(Distance * limit / combined, Duration, MovementCurve)
            : this;
    }
}

/// <summary>
/// 넉백 관련 수치정의 및 계산
/// </summary>
public static class KnockBackPolicy
{
    /// <summary>
    /// 수비자의 최종 넉백량을 반환
    /// </summary>
    public static KnockbackSpec DefenderKnockBack(in DamageResult result)
        => ResolveKnockback(result, false);

    /// <summary>
    /// 공격자가 받을 최종 넉백량을 반환
    /// </summary>
    public static KnockbackSpec AttackerKnockBack(in DamageResult result)
    {
        if (!result.IsParryRebound)
            return default;

        return ResolveKnockback(result, true);
    }

    private static KnockbackSpec ResolveKnockback(in DamageResult result, bool forAttacker)
    {
        CombatSettings.KnockbackSettings settings = CombatSettings.Current.Knockback;
        KnockBackLevel level = result.Request.KnockBackLevel;
        // 상한을 계산할 때 먼저 구한 쪽의 넉백 값은 다시 조회하지 않습니다.
        KnockbackSpec defender = settings.GetDefenderSpec(result.DefenseType, level, result.Request.ImpactProfile, out float limit);
        KnockbackSpec attacker = result.IsParryRebound ? settings.Parried.GetSpec(level) : default;
        KnockbackSpec spec = forAttacker ? attacker : defender;
        KnockbackSpec other = forAttacker ? defender : attacker;
        return IsValidContactDistance(result.ContactDistance)
            ? spec.LimitDistance(limit, other.Duration > 0f ? other.Distance : 0f) : spec;
    }

    public static bool CanApplyAttackPressure(in DamageResult result)
    {
        return result.Request.KnockBackLevel != KnockBackLevel.None && !result.IsParryRebound;
    }

    public static float GetAttackContactGap(in DamageResult result, float bodyWidth, float defenderRadius)
    {
        float contactGap = IsValidContactDistance(result.ContactDistance)
            ? result.ContactDistance : bodyWidth;
        Weapon weapon = result.Request.SourceWeapon;
        float weaponGap = weapon != null
            ? weapon.GetForwardReach(result.HitDirection) + defenderRadius
            : 0f;
        return Mathf.Max(bodyWidth, Mathf.Max(contactGap, weaponGap));
    }

    private static bool IsValidContactDistance(float contactDistance)
    {
        return contactDistance > 0f && !float.IsInfinity(contactDistance) && !float.IsNaN(contactDistance);
    }

    public static bool TryGetAttackPressureGeometry(
        Vector3 targetOffset,
        Vector3 contactDirection,
        out Vector3 direction,
        out float lateralDistance)
    {
        targetOffset.y = 0f;
        float distance = targetOffset.magnitude;
        lateralDistance = Vector3.ProjectOnPlane(targetOffset, contactDirection).magnitude;
        if (distance < 0.0001f || Vector3.Dot(targetOffset, contactDirection) <= 0f)
        {
            direction = Vector3.zero;
            return false;
        }

        direction = targetOffset / distance;
        return true;
    }

    /// <summary>상대가 실제로 밀린 위치를 기준으로, 몸이 겹치는 전진량만 잘라낸다. 옆이나 위로 가는 이동은 남긴다.</summary>
    public static Vector3 ClampAdvance(Vector3 deltaPosition, Vector3 targetOffset, float minimumDistance)
    {
        targetOffset.y = 0f;
        float currentDistance = targetOffset.magnitude;
        if (currentDistance < 0.0001f || minimumDistance <= 0f)
            return deltaPosition;

        Vector3 direction = targetOffset / currentDistance;
        float forwardDistance = Vector3.Dot(deltaPosition, direction);
        float allowedForwardDistance = Mathf.Max(0f, currentDistance - minimumDistance);
        float excessForwardDistance = Mathf.Max(0f, forwardDistance - allowedForwardDistance);

        return deltaPosition - direction * excessForwardDistance;
    }
}

/// <summary>
/// 지정된 이동거리를 지정된 시간안에 이동하기 위한 이동량 계산
/// </summary>
public sealed class KnockbackMotion
{
    private Vector3 direction;
    private float totalDistance;
    private float duration;
    private float elapsed;
    private float previousProgress;
    private AnimationCurve movementCurve;
    private Transform followingSource;
    private float contactGap;
    private int animationHash;

    public bool IsActive { get; private set; }
    internal bool HasTrackedAnimation => animationHash != 0;

    public bool IsFollowingAttack(Transform source) =>
        source != null && IsActive && ReferenceEquals(followingSource, source);

    /// <summary>
    /// 방향으로 spec만큼 이동 준비
    /// </summary>
    public void Ready(Vector3 worldDirection, KnockbackSpec spec)
    {
        worldDirection.y = 0f;

        if (worldDirection.sqrMagnitude <= 0.0001f || spec.Duration <= 0f)
        {
            Stop();
            return;
        }

        direction = worldDirection.normalized;
        totalDistance = spec.Distance;
        duration = spec.Duration;
        elapsed = 0f;
        previousProgress = 0f;
        movementCurve = spec.MovementCurve ?? CombatSettings.Current.Knockback.MovementCurve;
        followingSource = null;
        IsActive = true;
    }

    internal void TrackAnimation(int hash) => animationHash = hash;

    internal void CheckAnimation(int currentHash)
    {
        if (!HasTrackedAnimation || animationHash == currentHash)
            return;

        StopFollowingAttack();
        animationHash = 0;
    }

    public void FollowAttack(Transform source, Vector3 position)
    {
        if (!IsActive || source == null)
            return;

        followingSource = source;
        // 이미 적용된 넉백은 빼고, 실제로 접촉한 두 캐릭터의 간격만 기억합니다.
        contactGap = Vector3.Dot(position - source.position, direction) - totalDistance * previousProgress;
    }

    public Vector3 GetAttackPressureAdvance(Transform source, Vector3 requestedDelta, Vector3 position)
    {
        if (!IsFollowingAttack(source))
            return Vector3.zero;

        requestedDelta.y = 0f;
        float forwardDistance = Mathf.Max(0f, Vector3.Dot(requestedDelta, direction));
        float currentGap = Vector3.Dot(position - source.position, direction);
        float currentGoalGap = contactGap + totalDistance * previousProgress;
        return direction * Mathf.Clamp(currentGoalGap + forwardDistance - currentGap, 0f, forwardDistance);
    }

    public Vector3 ConstrainRootMotion(Vector3 deltaPosition)
    {
        if (!IsActive || totalDistance <= 0f || elapsed >= duration && followingSource == null)
            return deltaPosition;

        float opposingDistance = Vector3.Dot(deltaPosition, direction);
        return opposingDistance < 0f ? deltaPosition - direction * opposingDistance : deltaPosition;
    }

    public void StopFollowingAttack(Transform source)
    {
        if (!ReferenceEquals(followingSource, source))
            return;

        StopFollowingAttack();
    }

    public void StopFollowingAttack()
    {
        followingSource = null;
        IsActive = elapsed < duration;
    }

    /// <summary>
    /// 1 프레임에 적용할 이동량을 반환
    /// </summary>
    public Vector3 Step(float deltaTime)
    {
        if (!IsActive || deltaTime <= 0f)
            return Vector3.zero;

        elapsed = Mathf.Min(elapsed + deltaTime, duration);
        float normalizedTime = Mathf.Clamp01(elapsed / duration);
        float currentProgress = elapsed >= duration
            ? 1f
            : Mathf.Clamp(
            movementCurve.Evaluate(normalizedTime),
            previousProgress,
            1f);
        float frameProgress = currentProgress - previousProgress;
        previousProgress = currentProgress;

        float frameDistance = totalDistance * frameProgress;

        IsActive = elapsed < duration || followingSource != null;

        return direction * frameDistance;
    }

    /// <summary>
    /// 넉백 그만.
    /// </summary>
    public void Stop()
    {
        direction = Vector3.zero;
        totalDistance = 0f;
        duration = 0f;
        elapsed = 0f;
        previousProgress = 0f;
        followingSource = null;
        animationHash = 0;
        IsActive = false;
    }
}
