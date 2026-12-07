using UnityEngine;

/// <summary>넉백에 쓰는 거리와 시간.</summary>
[System.Serializable]
public struct KnockbackSpec
{
    [SerializeField, InspectorName("거리 (유닛)"), Min(0f)] private float distance;
    [SerializeField, InspectorName("시간 (초)"), Min(0f)] private float duration;

    public readonly float Distance => Mathf.Max(0f, distance);
    public readonly float Duration => Mathf.Max(0f, duration);

    public KnockbackSpec(float distance, float duration)
    {
        this.distance = distance;
        this.duration = duration;
    }
}

/// <summary>넉백 관련 수치정의 및 계산</summary>
public static class KnockbackPolicy
{
    /// <summary>한 타격으로 수비자와 공격자가 각각 받을 넉백을 정한다.</summary>
    internal static (KnockbackSpec Defender, KnockbackSpec Attacker) CalcKnockbackSpec(
        in DamageRequest request, DefenseType defense, float contactGap)
    {
        CombatSettings settings = CombatSettings.Current;
        KnockbackSpec knockbackSpec = settings.GetKnockback(defense, request);

        //강공격일 때
        if (request.IsHeavyAttack)
            return (knockbackSpec, default);
        
        float firstAttackGap = PlayerCombat.GetFirstAttackGap();
        // 반동이 없을 때
        if (!request.ParryRebound(defense))
        {
            float targetGap = GetTargetGap(request.TargetGap, firstAttackGap);
            return (CalcKnockbackDistance(knockbackSpec, contactGap, targetGap), default);
        }

        //반동이 있을 때
        knockbackSpec = CalcKnockbackDistance(knockbackSpec, contactGap, firstAttackGap);
        return (default, new KnockbackSpec(knockbackSpec.Distance, settings.Knockback.ReboundDuration));
    }

    /// <summary>일반 타격 후 남길 간격.</summary>
    public static float GetTargetGap(float targetGap, float firstAttackGap)
    {
        return targetGap <= 0f ? firstAttackGap : targetGap;
    }

    /// <summary>다음 공격에 필요한 간격을 계산한 후 반환</summary>
    public static KnockbackSpec CalcKnockbackDistance(KnockbackSpec knockbackSpec, float contactGap, float targetGap)
    {
        if (knockbackSpec.Duration > 0f && IsValidGap(targetGap) && IsValidGap(contactGap))
            return new KnockbackSpec(targetGap - contactGap, knockbackSpec.Duration);

        return knockbackSpec;
    }

    private static bool IsValidGap(float gap)
    {
        return gap > 0f && float.IsFinite(gap);
    }

    //============================== AnimPush ==============================

    /// <summary>애니메이션 전진량 적용 가능 여부 판단</summary>
    public static bool CanApplyAnimPush(in DamageResult result)
    {
        return result.Request.ImpactLevel != ImpactLevel.None && !result.IsParryRebound;
    }
}
