using UnityEngine;

/// <summary>선택된 공격의 거리 준비 상태와 제한 시간을 관리합니다.</summary>
public sealed class EnemyAttackPreparation
{
    public EnemyAttackData Attack { get; private set; }
    public EnemyAttackData CloseRangeFallback { get; private set; }
    public float Deadline { get; private set; }
    public bool IsPreparingRetreat { get; private set; }
    public float RetreatDistance { get; private set; }
    public bool IsRetreatReentry { get; private set; }

    private float distanceError;
    private float progressTime;

    public void SetAttack(EnemyAttackData attack, float now, float timeout)
    {
        Attack = attack;
        if (attack != CloseRangeFallback)
            CloseRangeFallback = null;
        distanceError = float.PositiveInfinity;
        progressTime = now;
        Deadline = now + timeout;
        IsPreparingRetreat = false;
        RetreatDistance = 0f;
        IsRetreatReentry = false;
    }

    public void MarkCloseRangeFallback(EnemyAttackData attack) => CloseRangeFallback = attack;

    public float GetRemainingTime(float now) => Attack != null ? Mathf.Max(0f, Deadline - now) : 0f;

    public void UpdateProgress(float currentDistanceError, float now, float tolerance)
    {
        if (currentDistanceError * distanceError < 0f
            || Mathf.Abs(distanceError) - Mathf.Abs(currentDistanceError) > tolerance)
        {
            distanceError = currentDistanceError;
            progressTime = now;
        }
    }

    public bool HasStalled(float now, float retryDelay) => now - progressTime >= retryDelay;

    public void PrepareRetreat(float distance)
    {
        IsPreparingRetreat = true;
        RetreatDistance = distance;
    }

    public void BeginReentry(float deadline)
    {
        IsRetreatReentry = true;
        Deadline = Mathf.Min(Deadline, deadline);
    }

    public bool CanStartAfterRetreat(EnemyAttackData attack, float now) => !IsPreparingRetreat
        || attack == Attack
        && now < Deadline;
}
