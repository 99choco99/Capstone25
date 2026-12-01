using UnityEngine;

/// <summary>선택된 공격의 거리 준비 상태와 제한 시간을 관리합니다.</summary>
public sealed class EnemyAttackPlan
{
    public EnemyAttackData Attack { get; private set; }
    public float EndTime { get; private set; }
    //반격 첫 타격의 목표 시각
    public float? CounterHitTime { get; private set; }

    private float lastRangeGap;
    private float lastProgressTime;

    //============ 공격 준비와 거리 조정 ============

    /// <summary>준비할 공격과 제한 시간을 설정하고 이전 거리 조정 기록을 초기화</summary>
    public void SetAttack(EnemyAttackData attack, float timeout, float? counterHitTime = null)
    {
        float now = Time.time;
        Attack = attack;
        lastRangeGap = float.PositiveInfinity;
        lastProgressTime = now;
        EndTime = now + timeout;
        CounterHitTime = counterHitTime;
    }

    /// <summary>시작 거리에 가까워지면 기록을 갱신하고 접근을 계속할지 확인</summary>
    public bool CheckApproach(float rangeGap, float minProgressDistance, float progressTimeout)
    {
        float now = Time.time;
        if (lastRangeGap - rangeGap > minProgressDistance)
        {
            lastRangeGap = rangeGap;
            lastProgressTime = now;
        }
        return now - lastProgressTime < progressTimeout;
    }

    public void Clear()
    {
        Attack = null;
        CounterHitTime = null;
    }
}
