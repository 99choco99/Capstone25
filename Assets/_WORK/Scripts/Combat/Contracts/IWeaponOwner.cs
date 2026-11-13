using UnityEngine;

/// <summary>
/// 무기를 지닌 객체들
/// </summary>
public interface IWeaponOwner
{
    /// <summary>
    /// 무기 가진 주인은 누구팀인지
    /// </summary>
    Faction OwnerFaction { get; }
    
    /// <summary>
    /// 이미 피해를 줬는지?
    /// </summary>
    bool HasProcessedTarget(IDamageable target);
    void OnWeaponHit(IDamageable target, Collider targetCollider, Weapon weapon, Vector3 hitPoint);
}
