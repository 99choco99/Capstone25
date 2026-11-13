using System.Collections.Generic;

/// <summary>한 공격 판정창에서 대상별 중복 접촉을 막고 피해 요청 전달</summary>
public sealed class HitTargetTracker
{
    private readonly HashSet<IDamageable> hitTargets = new();

    public bool HasProcessedTarget(IDamageable target) => hitTargets.Contains(target);

    public bool RequestDamage(IDamageable target, in DamageRequest request, out DamageResult result)
    {
        if (!hitTargets.Add(target))
        {
            result = default;
            return false;
        }

        result = target.ReceiveDamage(request);
        return result.IsAccepted;
    }

    public void Clear()
    {
        hitTargets.Clear();
    }
}
