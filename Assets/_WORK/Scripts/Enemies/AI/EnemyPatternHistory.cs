using System.Collections.Generic;
using UnityEngine;

/// <summary>실제로 시작한 패턴과 최근 모션/역할 이력을 관리합니다.</summary>
public sealed class EnemyPatternHistory
{
    public EnemyAttackData LastStartedPattern { get; private set; }
    public int ConsecutiveMotionUses => consecutiveMotionUses;

    private readonly List<EnemyAttackData> recentAttacks = new();
    private int consecutiveMotionUses;
    private readonly Dictionary<EnemyAttackRole, int> executedPatternCounts = new();

    public void Clear()
    {
        recentAttacks.Clear();
        consecutiveMotionUses = 0;
        executedPatternCounts.Clear();
        LastStartedPattern = null;
    }

    public void RecordStarted(EnemyAttackData attack, int memoryLimit)
    {
        consecutiveMotionUses = HasSameMotion(attack, LastStartedPattern) ? consecutiveMotionUses + 1 : 1;
        LastStartedPattern = attack;
        recentAttacks.Add(attack);
        while (recentAttacks.Count > Mathf.Max(0, memoryLimit))
            recentAttacks.RemoveAt(0);
        executedPatternCounts.TryGetValue(attack.PatternRole, out int count);
        executedPatternCounts[attack.PatternRole] = count + 1;
    }

    public int GetExecutedPatternCount(EnemyAttackRole role) => executedPatternCounts.TryGetValue(role, out int count)
        ? count
        : 0;

    public float ApplyRecentMotionWeight(float weight, EnemyAttackData attack, float multiplier)
    {
        foreach (EnemyAttackData recent in recentAttacks)
            if (HasSameMotion(attack, recent))
                weight *= Mathf.Clamp(multiplier, 0.1f, 1f);
        return weight;
    }

    public static bool HasSameMotion(EnemyAttackData first, EnemyAttackData second) => first != null && second != null
        && (first == second || (first.animationClip != null && second.animationClip != null
            ? first.animationClip == second.animationClip : first.AnimationHash == second.AnimationHash));
}
