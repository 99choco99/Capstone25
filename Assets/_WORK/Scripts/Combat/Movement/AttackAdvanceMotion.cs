using UnityEngine;

/// <summary>공격 클립의 누적 전진량으로 이번 틱의 전후 이동만 교체합니다.</summary>
internal sealed class AttackAdvanceMotion
{
    private CombatReachDatabase.Actor actor;
    private CombatReachDatabase.Advance advance;
    private float previousDistance;
    private bool hasResolvedActor;

    internal void Begin(AttackData attack, Transform root, EnemyData enemy = null,
        PlayerAttackData opening = null, PlayerAttackData sprint = null)
    {
        previousDistance = 0f;
        advance = null;
        if (!attack.HasHitWindow)
            return;

        if (!hasResolvedActor)
        {
            hasResolvedActor = true;
            var database = Resources.Load<CombatReachDatabase>(nameof(CombatReachDatabase));
            if (database != null && database.version == CombatReachDatabase.FormatVersion)
                actor = database.Find(enemy, root, opening, sprint);
        }
        advance = actor?.FindAdvance(attack);
    }

    internal bool TryApply(AttackData attack, AnimationController animation, Vector3 forward,
        float multiplier, ref Vector3 displacement)
    {
        if (advance == null || advance.attack != attack
            || !animation.TryGetAttackProgress(attack.AnimationHash, out float frame, out _))
            return false;

        forward.y = 0f;
        forward.Normalize();
        float distance = advance.Evaluate(frame, multiplier);
        float step = distance - previousDistance;
        // 충돌이나 최소 간격으로 잘린 이동을 다음 틱에 다시 밀어 넣지 않습니다.
        previousDistance = distance;
        displacement += forward * (step - Vector3.Dot(displacement, forward));
        return true;
    }
}
