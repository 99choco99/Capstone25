using System;
using UnityEngine;

/// <summary>
/// 방어 유형
/// </summary>
public enum DefenseType
{
    None,
    NormalGuard,
    Parry
}

/// <summary>
/// 피해 파이프라인에서 계산하는 순수 피해 묶음
/// </summary>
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

/// <summary>
/// 공격자가 수신자에게 보내는 피해 요청
/// </summary>
public readonly struct DamageRequest
{
    public GameObject Attacker { get; }
    public Weapon SourceWeapon { get; }
    public Vector3 HitPoint { get; }
    public Vector3 HitDirection { get; }

    private DamagePayload RequestedPayload { get; }
    private float GuardPostureDamage { get; }
    private float ParryPostureDamage { get; }
    public float DeflectedPostureDamage { get; }
    public KnockBackLevel KnockBackLevel { get; }
    public AttackImpactProfile ImpactProfile { get; }
    public bool CanGuard { get; }
    public DeflectResponse DeflectResponse { get; }
    public bool IsHeavyRebound => KnockBackLevel == KnockBackLevel.Heavy && DeflectResponse == DeflectResponse.Rebound;
    public bool UseHeavyDefenseFeedback => IsHeavyRebound
        || ImpactProfile != null
        && ImpactProfile.UseHeavyDefenseFeedback;

    /// <summary>
    /// 피해 요청
    /// </summary>
    public DamageRequest(Weapon sourceWeapon, AttackData attackData, Vector3 hitPoint, Vector3 hitDirection,
        float attackerScale = 1f, float hitWindowMultiplier = 1f)
    {
        if (attackData == null)
            throw new ArgumentNullException(nameof(attackData));

        hitDirection.y = 0f;
        Attacker = sourceWeapon.OwnerObject;
        SourceWeapon = sourceWeapon;
        HitPoint = hitPoint;
        HitDirection = hitDirection.sqrMagnitude > 0.0001f ? hitDirection.normalized : Vector3.zero;
        KnockBackLevel = attackData.ImpactLevel;
        ImpactProfile = attackData.ImpactProfile;
        CanGuard = attackData.CanGuard;
        DeflectResponse = attackData.DeflectResponse;

        hitWindowMultiplier = Mathf.Max(0f, hitWindowMultiplier);
        RequestedPayload = new DamagePayload(attackData.damage * attackerScale * hitWindowMultiplier,
            attackData.postureDamage * attackerScale * hitWindowMultiplier);
        GuardPostureDamage = Mathf.Max(0f, attackData.GuardPostureDamage) * attackerScale * hitWindowMultiplier;
        ParryPostureDamage = Mathf.Max(0f, attackData.ParryPostureDamage) * attackerScale * hitWindowMultiplier;
        DeflectedPostureDamage = Mathf.Max(0f, attackData.DeflectedPostureDamage) * hitWindowMultiplier;
    }

    /// <summary>피해 및 체간 피해 반환</summary>
    public DamagePayload GetDamage(DefenseType defense)
    {
        return defense switch
        {
            DefenseType.NormalGuard => new DamagePayload(0f, GuardPostureDamage),
            DefenseType.Parry => new DamagePayload(0f, ParryPostureDamage),
            _ => RequestedPayload
        };
    }
}

/// <summary>
/// 수비자가 실제로 처리한 타격의 결과
/// </summary>
public readonly struct DamageResult
{
    public DamageRequest Request { get; }

    /// <summary>수비자가 확정한 방어 결과</summary>
    public DefenseType DefenseType { get; }
    /// <summary>확정된 패링 결과와 공격 설정이 공격자 반동 조건을 만족하는지.</summary>
    public bool IsParryRebound => DefenseType == DefenseType.Parry && Request.DeflectResponse == DeflectResponse.Rebound;
    public float ContactDistance { get; }
    /// <summary>이번 피해를 적용하기 전부터 체간이 붕괴되어 있었는지.</summary>
    public bool WasPostureBroken { get; }

    public Vector3 HitPoint => Request.HitPoint;
    public Vector3 HitDirection => Request.HitDirection;

    internal DamageResult(in DamageRequest request, DefenseType defense, float contactDistance, bool wasPostureBroken)
    {
        Request = request;
        DefenseType = defense;
        ContactDistance = contactDistance;
        WasPostureBroken = wasPostureBroken;
    }
}
