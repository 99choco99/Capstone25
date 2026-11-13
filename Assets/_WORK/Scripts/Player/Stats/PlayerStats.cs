using System;
using UnityEngine;

/// <summary>
/// 포인트로 성장시킬 수 있는 플레이어 스탯
/// </summary>
public enum PlayerStatType
{
    Health,
    MaxPosture,
    AttackPower
}

public class PlayerStats : LivingEntity
{
    private Player player;

    public override Faction TargetFaction => Faction.PlayerTeam;
    public float AttackPower { get; private set; }
    public int Level { get; private set; }
    public int Exp { get; private set; }
    public int AbilityPoint { get; private set; }

    /// <summary>사망, 체력 소진, 체간 붕괴 여부만으로 행동 가능 상태를 확인합니다.</summary>
    public bool CanAct => !IsDead && !IsHealthDepleted && !IsPostureBroken;

    //UI 변경 이벤트
    public event Action<int, int> OnExpChanged;
    public event Action<PlayerStats> OnStatsChanged;

    //로직 이벤트

    protected override IDefenser Defenser => player.Combat;
    public float DamageScale => PlayerGrowthSettings.Current.GetDamageScale(AttackPower);
    protected override float DeflectPostureMultiplier => DamageScale;
    protected override CombatSettings.PostureRecovery PostureRecovery => CombatSettings.Current.PlayerPostureRecovery;
    protected override PostureRecoveryMode CurrentPostureRecoveryMode => player.StateMachine?.CurrentState?.PostureRecoveryMode
        ?? PostureRecoveryMode.Disabled;

    protected override void Awake()
    {
        base.Awake();
        AttackPower = 1f;

        player = GetComponent<Player>();
    }

    //게임 데이터 불러오기
    public void LoadPlayerData(PlayerData data)
    {
        MaxHp = data.maxHp;
        MaxPosture = data.maxPosture;
        AttackPower = data.attackPower;

        CurrentHp = Mathf.Clamp(data.currentHp, 0f, data.maxHp);

        ResetPosture();

        Level = data.level;
        Exp = data.exp;
        AbilityPoint = data.abilityPoint;

        Debug.Log("데이터 불러오기 성공");
    }

    //====================스탯 관련 ===========================

    public static long GetRequiredExpForNextLevel(int level) =>
        GetRequiredExpForNextLevel(level, GetExpPerLevel());

    private static long GetRequiredExpForNextLevel(int level, int expPerLevel)
    {
        if (level < 1)
            throw new ArgumentOutOfRangeException(nameof(level));

        return (long)level * expPerLevel;
    }

    private static int GetExpPerLevel()
    {
        int expPerLevel = PlayerGrowthSettings.Current.ExpPerLevel;
        if (expPerLevel < 1)
            throw new InvalidOperationException("레벨당 필요 경험치는 1 이상이어야 합니다.");

        return expPerLevel;
    }

    /// <summary>
    /// 경험치 증가
    /// </summary>
    public void AddExp(int addExp)
    {
        if (IsDead || addExp < 0)
            return;
        long remainingExp = (long)Exp + addExp;
        int previousLevel = Level;
        int expPerLevel = GetExpPerLevel();
        long requiredExp = GetRequiredExpForNextLevel(Level, expPerLevel);

        // 레벨업 조건 체크
        while (remainingExp >= requiredExp)
        {
            remainingExp -= requiredExp;
            Level++;
            AbilityPoint++;
            requiredExp = GetRequiredExpForNextLevel(Level, expPerLevel);
        }

        Exp = (int)remainingExp;
        bool leveledUp = Level != previousLevel;

        OnExpChanged?.Invoke(Exp, Level);
        if (leveledUp)
            OnStatsChanged?.Invoke(this);
    }

    /// <summary>
    /// 포인트로 스탯을 올리고 성공 여부를 반환한다.
    /// </summary>
    public bool UpgradeStat(PlayerStatType statType)
    {
        if (AbilityPoint <= 0)
            return false;

        float increase = PlayerGrowthSettings.Current.GetStatIncrease(statType);
        if (!(increase > 0f))
            return false;

        AbilityPoint--;
        switch (statType)
        {
            case PlayerStatType.Health:
                MaxHp += increase;
                break;
            case PlayerStatType.MaxPosture:
                MaxPosture += increase;
                break;
            case PlayerStatType.AttackPower:
                AttackPower += increase;
                break;
        }

        OnStatsChanged?.Invoke(this);
        return true;
    }
}
