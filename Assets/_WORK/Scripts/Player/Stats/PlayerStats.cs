using System;
using UnityEngine;

public enum PlayerStatType { Health, MaxPosture, AttackPower }

public class PlayerStats : LivingEntity
{
    private Player player;

    public override Faction TargetFaction => Faction.PlayerTeam;
    public float AttackPower { get; private set; }
    public int Level { get; private set; }
    public int Exp { get; private set; }
    public int AbilityPoint { get; private set; }

    public event Action<int, int> OnExpChanged;
    public event Action<PlayerStats> OnStatsChanged;

    protected override IDefender Defender => player.Combat;

    public float DamageRatio => PlayerGrowthSettings.Current.GetDamageRatio(AttackPower);
    protected override float ReflectedPostureMultiplier => DamageRatio;
    protected override CombatSettings.PostureRecovery PostureRecovery => CombatSettings.Current.PlayerPostureRecovery;
    protected override PostureRecoveryMode CurrentPostureRecoveryMode => player.StateMachine?.CurrentState?.PostureRecoveryMode ?? PostureRecoveryMode.Disabled;

    protected override void Awake()
    {
        base.Awake();
        AttackPower = 1f;
        player = GetComponent<Player>();
    }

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
    }

    //==================== 스탯 성장 ===========================

    public static long GetRequiredExpForNextLevel(int level)
    {
        if (level < 1)
            throw new ArgumentOutOfRangeException(nameof(level));
        int expPerLevel = PlayerGrowthSettings.Current.ExpPerLevel;
        if (expPerLevel < 1)
            throw new InvalidOperationException("레벨당 필요 경험치는 1 이상이어야 합니다.");
        return (long)level * expPerLevel;
    }

    public void AddExp(int addExp)
    {
        if (IsDead || addExp < 0)
            return;

        long remainingExp = (long)Exp + addExp;
        int previousLevel = Level;
        long requiredExp = GetRequiredExpForNextLevel(Level);

        while (remainingExp >= requiredExp)
        {
            remainingExp -= requiredExp;
            Level++;
            AbilityPoint++;
            requiredExp = GetRequiredExpForNextLevel(Level);
        }

        Exp = (int)remainingExp;
        OnExpChanged?.Invoke(Exp, Level);
        if (Level != previousLevel)
            OnStatsChanged?.Invoke(this);
    }

    public bool UpgradeStat(PlayerStatType statType)
    {
        if (AbilityPoint <= 0)
            return false;

        float increase = PlayerGrowthSettings.Current.GetStatIncrease(statType);
        if (increase <= 0f)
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
