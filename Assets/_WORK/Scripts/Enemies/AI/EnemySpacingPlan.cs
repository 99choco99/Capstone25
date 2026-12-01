using UnityEngine;

/// <summary>거리를 벌릴 때와 도착 후 옆걸음할 때 같은 목표 거리를 사용합니다.</summary>
public sealed class EnemySpacingPlan
{
    public float? DesiredDistance { get; private set; }
    public bool HasMovePlan { get; private set; }

    private float deadline;

    public void SetMovePlan(float desiredDistance, float spacingTime)
    {
        DesiredDistance = desiredDistance;
        deadline = Time.time + Mathf.Max(0.1f, spacingTime);
        HasMovePlan = true;
    }

    /// <summary>시간이 지나거나 목표에 도착하거나 플레이어가 바짝 붙으면 이동만 끝내고 목표 거리는 유지합니다.</summary>
    public void UpdateSpacing(EnemyData data, float currentDistance)
    {
        if (!HasMovePlan)
            return;

        CombatSettings settings = CombatSettings.Current;
        float arrivalDistance = DesiredDistance.Value - Mathf.Max(settings.EnemyArrivalTolerance, settings.EnemySpacingTolerance * 0.5f);
        bool reachedDistance = currentDistance >= arrivalDistance;
        bool playerTooClose = currentDistance <= data.ClosePressureDistance;
        if (Time.time >= deadline || reachedDistance || playerTooClose)
            HasMovePlan = false;
    }

    /// <summary>공격 직후에는 따로 물러나지 않고 그 순간의 간격을 유지합니다.</summary>
    public void HoldDistance(float distance)
    {
        DesiredDistance = distance;
        HasMovePlan = false;
    }

    public void Clear()
    {
        DesiredDistance = null;
        HasMovePlan = false;
    }
}
