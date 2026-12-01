using UnityEngine;

/// <summary>
/// 방어 상태와 공격 허용 조건의 공통 판정 규칙.
/// </summary>
public static class DefenseRules
{
    public static DefenseType GetDefenseResult(DefenseType currentDefense, in DamageRequest request, Vector3 forward, float guardAngle)
    {
        bool canDefend = currentDefense == DefenseType.Parry || (currentDefense == DefenseType.NormalGuard && request.CanGuard);
        return canDefend && IsFrontAttack(forward, request.HitDirection, guardAngle) ? currentDefense : DefenseType.None;
    }


    /// <summary>
    /// 공격 방향 판정 함수 
    /// </summary>
    public static bool IsFrontAttack(Vector3 forward, Vector3 hitDirection, float guardAngle)
    {
        forward.y = 0f;
        hitDirection.y = 0f;
        forward.Normalize();
        hitDirection.Normalize();
        if (forward == Vector3.zero || hitDirection == Vector3.zero)
            return false;

        float dot = Vector3.Dot(forward, hitDirection);
        float halfAngle = guardAngle / 2f;
        float threshold = Mathf.Cos(halfAngle * Mathf.Deg2Rad);
        return dot <= -threshold;
    }
}
