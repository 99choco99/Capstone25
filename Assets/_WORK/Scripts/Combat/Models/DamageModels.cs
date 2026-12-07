using System;
using UnityEngine;

/// <summary>방어 유형</summary>
public enum DefenseType
{
    None,
    Guard,
    Parry
}

/// <summary>피해 파이프라인에서 계산하는 순수 피해 묶음</summary>
public readonly struct DamagePayload
{
    public float HealthDamage { get; }
    public float PostureDamage { get; }

    public DamagePayload(float healthDamage, float postureDamage)
    {
        HealthDamage = Mathf.Max(0f, healthDamage);
        PostureDamage = Mathf.Max(0f, postureDamage);
    }
}

/// <summary>공격자가 수신자에게 보내는 피해 요청</summary>
public readonly struct DamageRequest
{
    public GameObject Attacker { get; }
    public Vector3 HitPoint { get; }
    public Vector3 HitDirection { get; }

    /// <summary>이번 접촉으로 남길 간격.</summary>
    public float TargetGap { get; }
    /// <summary>강공격 가드 시 밀어낼 거리</summary>
    public float HeavyGuardKnockbackDistance { get; }

    private DamagePayload Damage { get; }
    public float ReflectedPostureDamage { get; }
    public ImpactLevel ImpactLevel { get; }

    public bool CanGuard { get; }
    public bool CanRebound { get; }

    // Heavy는 타격 강도
    public bool IsHeavyAttack => ImpactLevel == ImpactLevel.Heavy;

    /// <summary>피해 요청</summary>
    public DamageRequest(Weapon sourceWeapon, AttackData attackData, Vector3 hitPoint, Vector3 hitDirection,
        float targetGap, float attackMultiplier = 1f, float hitMultiplier = 1f)
    {
        if (attackData == null)
            throw new ArgumentNullException(nameof(attackData));

        hitDirection.y = 0f;
        Attacker = sourceWeapon.OwnerObject;
        HitPoint = hitPoint;
        HitDirection = hitDirection.sqrMagnitude > 0.0001f ? hitDirection.normalized : Vector3.zero;
        TargetGap = targetGap;
        ImpactLevel = attackData.ImpactLevel;
        HeavyGuardKnockbackDistance = attackData.HeavyGuardKnockbackDistance;
        CanGuard = attackData.CanGuard;
        CanRebound = attackData.CanRebound;

        hitMultiplier = Mathf.Max(0f, hitMultiplier);
        Damage = new DamagePayload(attackData.damage * attackMultiplier * hitMultiplier,
            attackData.postureDamage * attackMultiplier * hitMultiplier);
        ReflectedPostureDamage = Mathf.Max(0f, attackData.ReflectedPostureDamage) * hitMultiplier;
    }

    internal bool ParryRebound(DefenseType defense) => defense == DefenseType.Parry && CanRebound;

    /// <summary>피해 및 체간 피해 반환</summary>
    public DamagePayload GetDamage(DefenseType defense)
    {
        return defense switch
        {
            DefenseType.Guard => new DamagePayload(0f, Damage.PostureDamage),
            DefenseType.Parry => new DamagePayload(0f, Damage.PostureDamage * 0.5f),
            _ => Damage
        };
    }
}

/// <summary>수비자가 실제로 처리한 타격의 결과</summary>
public readonly struct DamageResult
{
    public DamageRequest Request { get; }

    /// <summary>수비자가 확정한 방어 결과</summary>
    public DefenseType DefenseType { get; }
    /// <summary>확정된 패링 결과와 공격 설정이 공격자 반동 조건을 만족하는지.</summary>
    public bool IsParryRebound => Request.ParryRebound(DefenseType);
    /// <summary>이번 타격으로 수비자가 받을 넉백. 실제 이동은 피격·방어 모션을 시작한 뒤 적용한다.</summary>
    public KnockbackSpec DefenderKnockback { get; }
    /// <summary>공격자가 패링 반동을 받는 경우에만 적용할 넉백.</summary>
    public KnockbackSpec AttackerKnockback { get; }
    /// <summary>이번 피해를 적용하기 전부터 체간이 붕괴되어 있었는지.</summary>
    public bool WasPostureBroken { get; }

    public Vector3 HitPoint => Request.HitPoint;
    public Vector3 HitDirection => Request.HitDirection;

    internal DamageResult(in DamageRequest request, DefenseType defense, float contactGap, bool wasPostureBroken)
    {
        Request = request;
        DefenseType = defense;
        WasPostureBroken = wasPostureBroken;
        (DefenderKnockback, AttackerKnockback) = KnockbackPolicy.CalcKnockbackSpec(request, defense, contactGap);
    }
}
