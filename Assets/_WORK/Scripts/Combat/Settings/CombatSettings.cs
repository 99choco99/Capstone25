using System;
using UnityEngine;

/// <summary>공통 전투 수치와 공격별 타격 반응. 에셋 한 곳에서 조절</summary>
public sealed class CombatSettings : ScriptableObject
{
    private static CombatSettings current;

    /// <summary>씬마다 연결하지 않고 같은 설정 에셋을 한 번 불러와 공유.</summary>
    public static CombatSettings Current
    {
        get
        {
            if (current == null)
            {
                current = Resources.Load<CombatSettings>("CombatSettings");
                if (current == null)
                    throw new InvalidOperationException("Resources/CombatSettings 에셋이 필요합니다.");
            }
            return current;
        }
    }

    [Header("무기 판정")]
    [Tooltip("타격을 막는 장애물 레이어. 보스방 이동 제한은 제외.")]
    public LayerMask HitObstacleLayers = 1; // Default

    [Header("넉백")]
    public KnockbackSettings Knockback = new();

    [Header("플레이어 공용 입력 버퍼 (게임 시간 / 초)")]
    [Min(0f)] public float PlayerInputBufferTime = 0.25f;

    [Header("플레이어 가드·패링 (게임 시간 / 초)")]
    [InspectorName("기본 패링 시간"), Min(0f)] public float ParryWindow = 0.2f;
    [InspectorName("반복 방어 재입력 허용 시작"), Min(0f)] public float GuardRepeatInputStartTime = 0.2f;
    [InspectorName("반복 방어 효과 유지 시간"), Min(0f)] public float GuardRepeatEffectDuration = 0.6f;
    [InspectorName("중간 가드 반동 후 재방어 허용"), Min(0f)] public float GuardReinputMediumDelay = 0.4f;
    [InspectorName("강한 가드 반동 후 재방어 허용"), Min(0f)] public float GuardReinputHeavyDelay = 0.8f;
    [InspectorName("가드 입력 직후 제자리 유지 시간"), Min(0f)] public float GuardInputLockTime = 0.12f;
    [InspectorName("플레이어 가드 후 행동 대기"), Min(0f)] public float PlayerGuardRecoveryDuration = 0.5f;
    [InspectorName("플레이어 패링 후 행동 대기"), Min(0f)] public float PlayerParryRecoveryDuration = 0.2f;

    [Header("적 거리 여유 (유닛)")]
    [Tooltip("적의 후속타·이동 거리 판정에 쓰는 공통 여유 거리(m)")]
    [InspectorName("공통 거리 여유"), Min(0f)] public float EnemyDistanceMargin = 0.2f;

    /// <summary>적이 패링으로 반격을 예약한 뒤, 반격을 고르기까지 기다리는 시간.</summary>
    [Header("적 공통 AI (게임 시간 / 초)")]
    [Min(0f)] public float EnemyParryReactionDuration = 0.13333334f;
    [Tooltip("연속 방어를 판단하는 간격. 첫 방어 반응 시간은 별도.")]
    [Min(0f)] public float EnemyDefenseDecisionInterval = 0.1f;
    [InspectorName("적 뒷점프 재사용 대기 (초)"), Min(0f)] public float EnemyBackstepCooldown = 8f;

    [Header("적 가드·패링과 반격 (게임 시간 / 초)")]
    [InspectorName("연속 가드 기억 시간 (초)"), Min(0f)] public float EnemyGuardChainMemoryDuration = 1f;
    [Tooltip("적의 반격 첫 타가 플레이어의 방어 복귀 뒤에 닿도록 더하는 시간.")]
    [InspectorName("반격 첫 타 여유"), Min(0f)] public float CounterDefenseMargin = 0.1f;

    [Header("패링당한 공격자의 복귀")]
    [InspectorName("플레이어가 패링당한 후 행동 대기"), Min(0f)] public float PlayerParriedRecoveryDuration = 0.4f;
    [InspectorName("적 반동 이후 행동 가능 진행도"), Range(0f, 1f)] public float EnemyReboundExitProgress = 0.6f;

    [Header("플레이어 회피 (게임 시간 / 초)")]
    [InspectorName("회피 무적 시간"), Min(0f)] public float PlayerDodgeInvincibleDuration = 0.2f;
    [InspectorName("회피 전체 시간"), Min(0f)] public float PlayerDodgeDuration = 0.74f;

    [Header("플레이어 강공격 그로기 (반응 모션 종료 후 복귀)")]
    [InspectorName("회피 입력 복귀 허용 (초)"), Min(0f)] public float PlayerKnockdownDodgeDelay = 0.6f;
    [InspectorName("자동 복귀 대기 (초)"), Min(0f)] public float PlayerKnockdownRecoveryDelay = 1f;
    [Tooltip("복귀 동작을 시작한 뒤 다시 행동할 수 있기까지의 시간.")]
    [InspectorName("복귀 시작 후 행동 대기 (초)"), Min(0f)] public float PlayerKnockdownRecoveryDuration = 0.65f;
    [Tooltip("회피 입력으로 복귀할 때 대기 시간만 이 배율로 나눕니다.")]
    [InspectorName("회피 입력 복귀 시간 단축 배율"), Min(1f)] public float PlayerKnockdownEarlyRecoveryMultiplier = 1.25f;

    [Header("체간 회복")]
    [InspectorName("플레이어 체간 회복")]
    public PostureRecovery PlayerPostureRecovery = new()
    {
        Delay = 1f,
        RateRatio = 0.25f,
        GuardMultiplier = 2f
    };
    [Tooltip("적의 체력 구간별 체간 회복 설정. 회복 시점은 행동 상태에 따릅니다.")]
    [InspectorName("적 체간 회복")]
    public PostureRecovery EnemyPostureRecovery = new()
    {
        Delay = 0f,
        RateRatio = 60f / 660f,
        GuardMultiplier = 1f,
        HighHealthThreshold = 0.8f,
        MediumHealthThreshold = 0.6f,
        LowHealthThreshold = 0.4f,
        HighHealthMultiplier = 0.5f,
        MediumHealthMultiplier = 0.167f,
        LowHealthMultiplier = 0.0833f
    };

    [Header("체간 붕괴와 그로기 (게임 시간 / 초)")]
    [InspectorName("체간 붕괴 후 행동 대기"), Min(0f)] public float PlayerPostureBreakDuration = 1f;
    [InspectorName("체간 붕괴 후 회복까지 시간"), Min(0f)] public float EnemyPostureBreakRecoveryDelay = 2f;
    [InspectorName("그로기 진입 동작 시간"), Min(0f)] public float EnemyGroggyEnterDuration = 0.9f;
    [InspectorName("그로기 회복 동작 시간"), Min(0f)] public float EnemyGroggyRecoverDuration = 0.32f;

    [Header("인살 성공 보상")]
    [Tooltip("인살 성공 시 회복하는 최대 체간의 비율. 스킬 보너스는 별도.")]
    [InspectorName("인살 성공 시 최대 체간 회복 비율"), Range(0f, 1f)] public float DeathblowPostureRecoveryRatio = 0.34f;

    [Header("타격 연출 (히트스톱·화면 흔들림)")]
    [Tooltip("0은 정지, 1은 정상 속도.")]
    [InspectorName("히트스톱 중 시간 배율"), Range(0f, 1f)] public float HitStopTimeScale = 0.05f;
    [InspectorName("인살 히트스톱 (실제 초)"), Min(0f)] public float DeathblowHitStopDuration = 0.06f;
    [InspectorName("인살 화면 흔들림 강도"), Min(0f)] public float DeathblowShakeStrength = 0.25f;
    [InspectorName("붕괴 히트스톱 (실제 초)"), Min(0f)] public float PostureBreakHitStopDuration = 0.12f;
    [InspectorName("붕괴 화면 흔들림 강도"), Min(0f)] public float PostureBreakShakeStrength = 0.36f;

    // 등급별 수치와 밀림 곡선의 원본은 Resources/CombatSettings 에셋이다. 새 설정이 필요하면 그 에셋을 복제한다.
    [Header("공격 등급별 반응")]
    [InspectorName("Light - 약한 공격"), SerializeField]
    private ImpactReaction light = new();

    [InspectorName("Medium - 중간 공격"), SerializeField]
    private ImpactReaction medium = new();

    [InspectorName("Heavy - 강한 공격"), SerializeField]
    private ImpactReaction heavy = new();

    //============================== 공격별 타격 반응 ==============================

    /// <summary>이번 공격 등급의 설정.</summary>
    public ImpactReaction GetImpactReaction(ImpactLevel impactLevel) => impactLevel switch
    {
        ImpactLevel.Medium => medium,
        ImpactLevel.Heavy => heavy,
        _ => light
    };

    //============================== 넉백 거리와 시간 ==============================

    /// <summary>실제 전투용 넉백 반환</summary>
    internal KnockbackSpec GetKnockback(DefenseType defense, in DamageRequest request)
    {
        if (request.IsHeavyAttack)
        {
            // 강공격은 수비자를 멀리 밀어 공방을 끊는다.
            if (defense != DefenseType.None)
                return GetHeavyGuardKnockback(request.HeavyGuardKnockbackDistance);

            //강공격 피격시
            return Knockback.HeavyHit;
        }

        //일반 공방
        return GetNormalKnockback(request.ImpactLevel, defense);
    }

    /// <summary>에디터에서 읽는 코드</summary>
    public KnockbackSpec GetGuardKnockbackEditor(AttackData attack)
    {
        return attack.ImpactLevel == ImpactLevel.Heavy
            ? GetHeavyGuardKnockback(attack.HeavyGuardKnockbackDistance)
            : GetNormalKnockback(attack.ImpactLevel, DefenseType.Guard);
    }

    /// <summary>강공격일 때</summary>
    private KnockbackSpec GetHeavyGuardKnockback(float attackKnockbackDistance)
    {
        return attackKnockbackDistance > 0f
            ? new KnockbackSpec(attackKnockbackDistance, Knockback.HeavyGuard.Duration)
            : Knockback.HeavyGuard;
    }

    /// <summary>강공격이 아닐 때 </summary>
    private KnockbackSpec GetNormalKnockback(ImpactLevel impactLevel, DefenseType defense)
    {
        if (impactLevel == ImpactLevel.None)
            return default;

        KnockbackBox knockbackBox = impactLevel == ImpactLevel.Medium ? Knockback.Medium : Knockback.Light;
        // 튕겨낸 패링은 가드 거리만큼 공격자가 대신 밀린다.
        float duration = defense == DefenseType.None ? knockbackBox.HitDuration : knockbackBox.GuardDuration;
        return new KnockbackSpec(0f, duration);
    }

    //============================== 방어 후 행동 시간 ==============================

    // 일반 강공격은 패링해도 가드와 같은 시간에 행동을 재개한다.
    private static bool UsesParryTiming(in DamageResult result) =>
        result.DefenseType == DefenseType.Parry && !result.Request.IsHeavyAttack;

    public float GetGuardReinputDelay(in DamageResult result)
    {
        if (UsesParryTiming(result))
            return 0f;

        return result.Request.ImpactLevel switch
        {
            ImpactLevel.Medium => GuardReinputMediumDelay,
            ImpactLevel.Heavy => GuardReinputHeavyDelay,
            _ => 0f
        };
    }

    public float GetPlayerDefenseRecovery(in DamageResult result) =>
        UsesParryTiming(result) ? PlayerParryRecoveryDuration : PlayerGuardRecoveryDuration;

    //============================== 인스펙터 설정 묶음 ==============================

    [Serializable]
    public sealed class KnockbackSettings
    {
        [InspectorName("Light - 약한 공격 밀림")] public KnockbackBox Light = new();
        [InspectorName("Medium - 중간 공격 밀림")] public KnockbackBox Medium = new();
        [InspectorName("강한 충격의 직격 (일반·위협 공통)")]
        public KnockbackSpec HeavyHit;
        [InspectorName("강공격 방어 성공 (가드·패링 공통)")] public KnockbackSpec HeavyGuard;

        [InspectorName("패링당한 공격자의 반동 시간 (초)"), Min(0f)] public float ReboundDuration = 0.4f;
        [InspectorName("시간 대비 누적 이동 비율")]
        [Tooltip("가로는 시간 비율, 세로는 누적 이동 비율. (0, 0)에서 (1, 1)까지.")]
        public AnimationCurve MovementCurve = new(new Keyframe(0f, 0f, 0f, 3f), new Keyframe(1f, 1f, 0f, 0f)); //1 - (1-t)^3 (Cubic Ease-Out)
    }

    /// <summary>직격, 가드, 패링의 기본 밀림값.</summary>
    [Serializable]
    public sealed class KnockbackBox
    {
        [InspectorName("피격 밀림 시간 (초)"), Min(0f)] public float HitDuration;
        [InspectorName("가드·패링 밀림 시간 (초)"), Min(0f)] public float GuardDuration;
    }

    /// <summary>한 공격 등급의 경직, 연출 수치</summary>
    [Serializable]
    public sealed class ImpactReaction
    {
        [Header("피격 경직 (게임 시간 / 초)")]
        [Tooltip("직접 맞은 뒤 행동할 수 있기까지의 시간. 밀림·모션 속도는 그대로.")]
        [InspectorName("최소 행동 불가 시간"), Min(0f)] public float HitRecoveryDuration = 0.4f;
        [InspectorName("플레이어 방어 복귀 시간"), Min(0f)] public float HitGuardRecoveryDuration = 0.2f;

        [Header("히트스톱 (실제 시간 / 초)")]
        [InspectorName("일반 피격·가드"), Min(0f)] public float ContactHitStop = 0.03f;
        [InspectorName("패링"), Min(0f)] public float ParryHitStop = 0.065f;
        [InspectorName("가드 불가 공격의 직접 피격"), Min(0f)] public float SpecialHitStop = 0.04f;

        [Header("화면 흔들림 강도 (0이면 없음)")]
        [InspectorName("직접 피격"), Min(0f)] public float HitShake = 0.1f;
        [InspectorName("일반 가드"), Min(0f)] public float GuardShake = 0.08f;
        [InspectorName("패링"), Min(0f)] public float ParryShake = 0.22f;
        [InspectorName("가드 불가 공격의 직접 피격"), Min(0f)] public float SpecialHitShake = 0.22f;

        /// <summary>DefenseType에 따라 어떤 연출값을 쓸지 설정</summary>
        public float GetHitStopDuration(in DamageResult result) => result.DefenseType switch
        {
            DefenseType.Parry => ParryHitStop,
            DefenseType.Guard => ContactHitStop,
            _ => result.Request.CanGuard ? ContactHitStop : SpecialHitStop
        };

        public float GetShakeStrength(in DamageResult result) => result.DefenseType switch
        {
            DefenseType.Parry => ParryShake,
            DefenseType.Guard => GuardShake,
            _ => result.Request.CanGuard ? HitShake : SpecialHitShake
        };
    }

    [Serializable]
    public sealed class PostureRecovery
    {
        [InspectorName("피해·피격 반응 후 회복 대기 (초)"), Min(0f)] public float Delay = 2f;
        [InspectorName("초당 최대 체간 회복 비율"), Min(0f)] public float RateRatio = 0.25f;
        [InspectorName("가드 회복 배율"), Min(1f)] public float GuardMultiplier = 2f;

        [Header("체력 구간 경계 (높은 값부터)")]
        [InspectorName("높은 체력 경계"), Range(0f, 1f)] public float HighHealthThreshold = 0.75f;
        [InspectorName("중간 체력 경계"), Range(0f, 1f)] public float MediumHealthThreshold = 0.5f;
        [InspectorName("낮은 체력 경계"), Range(0f, 1f)] public float LowHealthThreshold = 0.25f;

        [Header("체력 구간별 회복 배율")]
        [InspectorName("중간 경계 초과"), Min(0f)] public float HighHealthMultiplier = 0.75f;
        [InspectorName("낮은 경계 초과"), Min(0f)] public float MediumHealthMultiplier = 0.5f;
        [InspectorName("낮은 경계 이하"), Min(0f)] public float LowHealthMultiplier = 0.25f;

        /// <summary>hp 비율당 체간 회복률 가져오기</summary>
        public float GetHealthMultiplier(float hpPercentage)
        {
            if (hpPercentage > HighHealthThreshold)
                return 1f;
            if (hpPercentage > MediumHealthThreshold)
                return HighHealthMultiplier;
            if (hpPercentage > LowHealthThreshold)
                return MediumHealthMultiplier;
            return LowHealthMultiplier;
        }
    }
}
