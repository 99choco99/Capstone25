using System;
using UnityEngine;

/// <summary>
/// 적 전용 기본 스탯과 목숨을 관리
/// </summary>
public class EnemyStats : LivingEntity
{
    private Enemy enemy;
    private float autoDeathTime = float.PositiveInfinity;
    public override Faction TargetFaction => Faction.EnemyTeam;
    [SerializeField] private EnemyData enemyData;
    public EnemyData Data => enemyData;

    public int EnemyId => enemyData.id;
    public int ExpReward => enemyData.exp;

    public event Action<int, int> OnLifeChanged;

    [field: Header("목숨")]
    [field: SerializeField, Min(1)] public int MaxLife { get; private set; }
    public int CurrentLife { get; private set; }

    internal bool IsDeathDelayOver => Time.time >= autoDeathTime;

    protected override IDefenser Defenser => enemy.Combat;
    protected override PostureRecoveryMode CurrentPostureRecoveryMode => enemy.StateMachine?.CurrentState?.PostureRecoveryMode
        ?? PostureRecoveryMode.Disabled;

    protected override void Awake()
    {
        base.Awake();

        enemy = GetComponent<Enemy>();
        Initialize(enemyData);
    }

    /// <summary>EnemyData로 기본 데이터 초기화</summary>
    private void Initialize(EnemyData data)
    {
        if (data == null)
        {
            Debug.LogError("EnemyStats: 초기화할 EnemyData가 없음", this);
            return;
        }

        MaxHp = Mathf.Max(1f, data.hp);
        MaxPosture = Mathf.Max(1f, data.posture);
        MaxLife = Mathf.Max(1, MaxLife);
        CurrentLife = MaxLife;
        RestoreHealthAndPosture();
    }

    // 체력이 0 이 됐을 때 
    protected override void HandleHealthDepleted()
    {
        if (MaxLife == 1 && enemyData.deathblowGraceTime > 0f)
            autoDeathTime = Time.time + enemyData.deathblowGraceTime;
    }

    /// <summary>
    /// 인살 또는 hp0 으로 목숨을 하나 소모
    /// </summary>
    /// <returns>최종 사망했거나 이미 사망 상태라면 true.</returns>
    public bool LoseLife()
    {
        if (IsDead)
            return true;

        CurrentLife = Mathf.Max(0, CurrentLife - 1);
        OnLifeChanged?.Invoke(CurrentLife, MaxLife);

        if (CurrentLife == 0)
        {
            Die();
            return true;
        }

        RestoreHealthAndPosture();
        return false;
    }

    /// <summary>체력을 전부 회복한 뒤 체간을 초기화</summary>
    public void RestoreHealthAndPosture()
    {
        autoDeathTime = float.PositiveInfinity;
        RestoreHealth(MaxHp);
        ResetPosture();
    }

    /// <summary>
    /// 체력 구간별 체간 회복 속도 조절
    /// </summary>
    protected override CombatSettings.PostureRecovery PostureRecovery => CombatSettings.Current.EnemyPostureRecovery;
}
