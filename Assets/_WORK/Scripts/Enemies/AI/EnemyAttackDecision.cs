using UnityEngine;

/// <summary>직전 공방 결과를 기억하고 공격 가중치와 후퇴 조건을 정합니다.</summary>
internal sealed class EnemyAttackDecision
{
    private enum Contact { None, WasDeflected, ParriedPlayer, BlockedPlayer }

    private Contact lastContact;
    private bool startRetreatCooldownOnFinish;
    private float nextBackstepTime = float.NegativeInfinity;

    private float scaledDistance;

    private bool IsCloseExchange => lastContact == Contact.WasDeflected && scaledDistance < 2.5f
        || lastContact == Contact.BlockedPlayer && scaledDistance < 2f;

    //============ 행동 선택 ============

    /// <summary>배율을 적용한 현재 거리를 저장</summary>
    public void SetScaledDistance(float distance) => scaledDistance = distance;

    public bool BackstepCheck(EnemyAttackData attack) =>
        attack.PatternType == EnemyAttackPatternType.Retreat && lastContact != Contact.ParriedPlayer && !IsCloseExchange;

    public bool CanTryBackstep() => scaledDistance <= 3f && Time.time >= nextBackstepTime;

    /// <summary>기본 가중치에 가드 직후 거리 보정을 적용</summary>
    public float GetWeight(EnemyAttackData attack, float currentDistance)
    {
        float weight = attack.SelectionWeight;
        // 가드 후에는 제자리 근접 예외보다 원래 시작 거리에 맞는 공격을 우선합니다.
        if (lastContact == Contact.BlockedPlayer && IsCloseExchange && !attack.IsInStartRange(currentDistance))
            weight *= 0.25f;

        return weight;
    }

    //============ 실제로 시작한 행동과 공방 결과 ============

    /// <summary>공격이 실제로 시작될 때 직전 공방 결과를 한 번 사용</summary>
    public void RecordAttackStart(EnemyAttackData attack)
    {
        startRetreatCooldownOnFinish = attack.PatternType == EnemyAttackPatternType.Retreat && !IsCloseExchange;
        lastContact = Contact.None;
    }

    /// <summary>적이 플레이어의 공격을 가드하거나 패링한 결과를 기록</summary>
    public void RecordDefenseResult(DefenseType defense)
    {
        if (defense == DefenseType.Parry) lastContact = Contact.ParriedPlayer;
        else if (defense == DefenseType.NormalGuard) lastContact = Contact.BlockedPlayer;
        else ResetExchange();
    }

    /// <summary>공격이 끝나면 후퇴 대기와 패링당한 기록을 갱신</summary>
    public void RecordAttackEnd(bool completed, bool rebounded)
    {
        if (startRetreatCooldownOnFinish && completed)
            nextBackstepTime = Time.time + 30f;

        startRetreatCooldownOnFinish = false;
        if (rebounded)
            lastContact = Contact.WasDeflected;
    }

    /// <summary>직전 공방 결과와 후퇴 상태를 초기화</summary>
    public void ResetExchange()
    {
        lastContact = Contact.None;
        startRetreatCooldownOnFinish = false;
    }

    /// <summary>후퇴 대기 시간을 초기화</summary>
    public void ResetCooldowns() => nextBackstepTime = float.NegativeInfinity;
}
