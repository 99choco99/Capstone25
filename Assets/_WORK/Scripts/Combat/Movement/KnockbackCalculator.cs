using UnityEngine;

/// <summary>지정된 이동거리를 지정된 시간안에 이동하기 위한 이동량 계산</summary>
public sealed class KnockbackCalculator
{
    private Vector3 knockbackDirection;
    private KnockbackSpec knockbackSpec;
    private float elapsed;
    private float movedRatio;
    private AnimationCurve movementCurve;
    private int animationHash;

    private Transform attacker;
    private float baseGap;

    private bool IsActive => elapsed < knockbackSpec.Duration || attacker != null;

    //================================== 타격 넉백 ==================================

    /// <summary>방향으로 spec만큼 이동 준비</summary>
    public void Begin(Vector3 worldDirection, KnockbackSpec spec, int trackedAnimationHash = 0)
    {
        Stop();
        worldDirection.y = 0f;
        if (worldDirection.sqrMagnitude <= 0.0001f || spec.Duration <= 0f)
            return;

        knockbackDirection = worldDirection.normalized;
        knockbackSpec = spec;
        animationHash = trackedAnimationHash;
        movementCurve = CombatSettings.Current.Knockback.MovementCurve;
    }

    /// <summary>1 프레임에 적용할 이동량을 반환</summary>
    public Vector3 Step(float deltaTime)
    {
        float duration = knockbackSpec.Duration;
        if (elapsed >= duration || deltaTime <= 0f)
            return Vector3.zero;

        elapsed = Mathf.Min(elapsed + deltaTime, duration);
        float totalMovedRatio;
        if (elapsed >= duration)
        {
            totalMovedRatio = 1f;
        }
        else
        {
            float timeRatio = elapsed / duration;
            totalMovedRatio = movementCurve.Evaluate(timeRatio);
        }

        float frameDistance = knockbackSpec.Distance * (totalMovedRatio - movedRatio);
        movedRatio = totalMovedRatio;
        return knockbackDirection * frameDistance;
    }

    /// <summary>모든 종류의 넉백 그만.</summary>
    public void Stop()
    {
        elapsed = 0f;
        knockbackSpec = default;
        movedRatio = 0f;
        attacker = null;
        animationHash = 0;
    }

    internal void UpdateAnimationTracking(int currentHash)
    {
        if (animationHash == 0 || animationHash == currentHash)
            return;

        attacker = null;
        animationHash = 0;
    }

    //============================== AnimPush ==============================

    /// <summary>
    /// AnimPush 시작 세팅. 일반 넉백이랑 같은 프레임에 계산되기 때문에 값도 같이써야됨. 
    /// </summary>
    public bool SetAnimPush(Transform source, Vector3 horizontalOffset)
    {
        if (!IsActive)
            return false;

        attacker = source;

        baseGap = Vector3.Dot(horizontalOffset, knockbackDirection);
        return true;
    }
    
    /// <summary>
    /// 1프레임당 이동할 AnimPush 수치 계산
    /// </summary>
    public Vector3 CalculateAnimPush(Vector3 attackerMovement, Vector3 defenderPosition)
    {
        float attackerForwardDistance = Vector3.Dot(attackerMovement, knockbackDirection);
        if (attackerForwardDistance <= 0f)
            return Vector3.zero;

        float currentGap = Vector3.Dot(defenderPosition - attacker.position, knockbackDirection);
        float knockbackGap = baseGap + knockbackSpec.Distance * movedRatio;

        float gapAfterMove = currentGap - attackerForwardDistance;
        float pushDistance = Mathf.Clamp(knockbackGap - gapAfterMove, 0f, attackerForwardDistance);
        return knockbackDirection * pushDistance;
    }

    /// <summary>공격자인가?</summary>
    public bool IsAttacker(Transform source) => ReferenceEquals(attacker, source);

    public void ClearPushAttacker(Transform source)
    {
        if (IsAttacker(source))
            attacker = null;
    }
}
