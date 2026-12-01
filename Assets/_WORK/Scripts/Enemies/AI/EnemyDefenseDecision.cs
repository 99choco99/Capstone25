using UnityEngine;

/// <summary>플레이어의 공격에 반응할 방어를 선택하는 클래스</summary>
internal sealed class EnemyDefenseDecision
{
    internal readonly struct PlannedDefense
    {
        public DefenseType Type { get; }
        public float ReadyTime { get; }

        public PlannedDefense(DefenseType type, float readyTime)
        {
            Type = type;
            ReadyTime = readyTime;
        }
    }

    private const float MaxParryChance = 0.7f;

    private readonly EnemyAttackObserver observer;
    private readonly EnemyData data;

    private int attackVersion = -1;
    private PlannedDefense? decision;
    private float lastDecisionTime = float.NegativeInfinity;
    private int guardCount;
    private float lastGuardTime;
    private bool IsExpired => Time.time >= lastGuardTime + CombatSettings.Current.EnemyGuardPressureMemoryDuration;

    public EnemyDefenseDecision(EnemyAttackObserver observer, EnemyData data)
    {
        this.observer = observer;
        this.data = data;
    }

    //============ 방어 선택 ============

    /// <summary>플레이어 공격에 대응할지 고르고 반환</summary>
    public EnemyIntent? GetIntent()
    {
        if (!observer.IsAttackInRange() || !GetDefense(out var defense) || defense.Type == DefenseType.None)
            return null;

        float reactionTime = observer.AttackCommittedTime + Mathf.Max(0f, data.defenseReactionTime);
        if (Time.time < Mathf.Max(defense.ReadyTime, reactionTime))
            return EnemyIntent.Hold();

        FinishDecision();
        return EnemyIntent.Guard(defense.Type);
    }

    /// <summary>같은 공격에는 같은 결정을 반환</summary>
    internal bool GetDefense(out PlannedDefense defense)
    {
        int currentVersion = observer.CurrentAttackVersion;
        if (currentVersion != attackVersion)
        {
            attackVersion = currentVersion;
            lastDecisionTime = Mathf.Max(Time.time, lastDecisionTime + CombatSettings.Current.EnemyDefenseDecisionInterval);
            decision = new PlannedDefense(ChooseDefense(), Mathf.Max(observer.DefenseStartTime, lastDecisionTime));
        }

        defense = decision.GetValueOrDefault();
        return decision.HasValue;
    }

    /// <summary>기본 확률과 연속 가드 횟수로 랜덤하게 선택</summary>
    private DefenseType ChooseDefense()
    {
        if (IsExpired)
            ClearGuardCount();

        int roll = UnityEngine.Random.Range(1, 101);
        float defenseChance = data.parryChance + data.normalGuardChance;
        if (roll > defenseChance * 100f)
            return DefenseType.None;

        float parryChance = Mathf.Min(MaxParryChance, data.parryChance + guardCount * data.ParryIncrement);
        return roll <= parryChance * 100f ? DefenseType.Parry : DefenseType.NormalGuard;
    }

    //============ 방어 결과와 초기화 ============

    /// <summary>방어를 결정했던 공격 버전을 남겨둠</summary>
    internal void FinishDecision()
    {
        attackVersion = observer.CurrentAttackVersion;
        decision = null;
    }

    /// <summary>일반 가드가 이어지면 횟수를 쌓고 다른 결과면 초기화</summary>
    public void RecordDefenseResult(DefenseType defense)
    {
        if (defense != DefenseType.NormalGuard)
        {
            ClearGuardCount();
            return;
        }

        guardCount = IsExpired ? 1 : guardCount + 1;
        lastGuardTime = Time.time;
    }

    public void ClearGuardCount() => guardCount = 0;

    public void Reset()
    {
        ClearGuardCount();
        lastDecisionTime = float.NegativeInfinity;
        if (!observer.IsPlayerAttacking)
            decision = null;
    }
}
