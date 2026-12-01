public interface IDamageable
{
    /// <summary>아군 공격을 걸러내기 위한 팀 표식</summary>
    Faction TargetFaction { get; }

    /// <summary>
    /// 타격을 처리하면 true를 반환
    /// </summary>
    bool ReceiveDamage(in DamageRequest request, out DamageResult result);

    /// <summary>
    /// 체간 피해를 받도록 요청
    /// </summary>
    void ReceivePostureDamage(float postureDamage);
}
