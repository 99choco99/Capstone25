using System.Collections.Generic;
using UnityEngine;

/// <summary>AI의 의도 종류</summary>
public enum EnemyIntentType { HoldPosition, Chase, Strafe, Attack, Guard, Counter }

/// <summary>AI의 의도 정보</summary>
public readonly struct EnemyIntent
{
    public EnemyIntentType Type { get; }
    public Vector3 PlayerPosition { get; }
    public EnemyAttackData AttackData { get; }
    public DefenseType Defense { get; }
    public float StopDistance { get; }

    private EnemyIntent(EnemyIntentType type, Vector3 playerPosition = default, EnemyAttackData attack = null, DefenseType defense = DefenseType.None, float stopDistance = 0f)
    {
        Type = type;
        PlayerPosition = playerPosition;
        AttackData = attack;
        Defense = defense;
        StopDistance = stopDistance;
    }

    public static EnemyIntent Hold() => new(EnemyIntentType.HoldPosition);
    public static EnemyIntent Chase(Vector3 playerPosition, float stopDistance) => new(EnemyIntentType.Chase, playerPosition, stopDistance: stopDistance);
    public static EnemyIntent Strafe(Vector3 playerPosition) => new(EnemyIntentType.Strafe, playerPosition);
    public static EnemyIntent Attack(EnemyAttackData attack) => new(EnemyIntentType.Attack, default, attack);
    public static EnemyIntent Counter(EnemyAttackData attack) => new(EnemyIntentType.Counter, default, attack);
    public static EnemyIntent Guard(DefenseType defense) => new(EnemyIntentType.Guard, default, null, defense);
}

/// <summary>다음 행동을 결정하는 AI 두뇌</summary>
[RequireComponent(typeof(EnemyAttackObserver))]
public class EnemyAIController : MonoBehaviour
{
    private Enemy enemy;
    private EnemyMotor motor;
    private EnemyData data;

    private readonly List<EnemyAttackData> attackCandidates = new();

    private EnemyAttackData lastPattern;
    private float longestInitiativeDistance;

    private EnemyAttackSituation attackSituation = EnemyAttackSituation.Normal;
    private bool hasCheckedStrafe;
    private EnemyAttackData skippedAttack;

    private float nextInitiativeTime;
    private float nextBackstepTime;
    private float chaseRetryTime;
    private float parryTime = float.NegativeInfinity;

    internal EnemyDefenseDecision Defense { get; private set; }

    public bool IsWaitingToChooseCounter => parryTime >= 0f;
    private static bool IsPlayerPostureBroken => Player.Instance != null && Player.Instance.Stats.IsPostureBroken;

    //============ 참조 연결 ============

    /// <summary>컴포넌트 연결</summary>
    private void Awake()
    {
        enemy = GetComponent<Enemy>();
        EnemyAttackObserver observer = GetComponent<EnemyAttackObserver>();
        EnemyStats stats = GetComponent<EnemyStats>();
        motor = GetComponent<EnemyMotor>();
        data = stats.Data;
        Defense = new EnemyDefenseDecision(observer, data);
        foreach (EnemyAttackData attack in data.pattern)
            if (attack != null && attack.HasHitWindow && attack.CanStartPattern(EnemyAttackSituation.Normal))
                longestInitiativeDistance = Mathf.Max(longestInitiativeDistance, attack.InitiativeDistance);
    }

    //============ 행동 의도 선택 ============

    /// <summary>현재 감지 값을 읽고 이번 프레임의 행동 의도를 반환</summary>
    public EnemyIntent SelectIntent(in EnemySenseInfo playerInfo, bool canMove)
    {
        //대상이 없으면 교전 초기화
        if (!playerInfo.HasPlayerPosition)
        {
            ResetCombat();
            return EnemyIntent.Hold();
        }

        bool shouldHoldPosition = Time.time < chaseRetryTime || enemy.StateMachine.EnemyGuardState.IsHoldingGuardPose;
        //시야에서 놓치면 추격 또는 대기
        if (!playerInfo.CanSeePlayer)
        {
            ResetCombat();
            return shouldHoldPosition ? EnemyIntent.Hold() : EnemyIntent.Chase(playerInfo.LastPosition, data.combatRange);
        }

        // 패링으로 얻은 반격 기회는 한 번만 사용
        if (IsWaitingToChooseCounter)
            return SelectCounterIntent(playerInfo);

        //공격보다 방어 판단이 우선
        if (Defense.GetIntent() is EnemyIntent defenseIntent)
            return defenseIntent;

        if (shouldHoldPosition)
            return EnemyIntent.Hold();

        return SelectCombatIntent(playerInfo, canMove);
    }

    //======================== 일반 교전과 공격 대기 =======================

    /// <summary>교전과 공격 대기 중 할 행동을 고름.</summary>
    private EnemyIntent SelectCombatIntent(in EnemySenseInfo playerInfo, bool canMove)
    {
        float gap = playerInfo.Gap;
        bool isClose = gap <= data.CloseCombatDistance;
        bool playerPostureBroken = IsPlayerPostureBroken;
        bool waitingInCloseCombat = isClose && !playerPostureBroken && attackSituation == EnemyAttackSituation.Normal && Time.time < nextInitiativeTime;
        bool canStrafe = canMove && !playerPostureBroken && (!isClose || waitingInCloseCombat);
        float observationGap = motor.ObservationGap;
        float maxStrafeGap = observationGap + data.strafeChaseMargin;

        // 약간 멀리 있을 때 strafe
        if (canStrafe && motor.IsStrafing && gap <= maxStrafeGap)
            return EnemyIntent.Strafe(playerInfo.LastPosition);

        //추격
        bool canInitiate = attackSituation == EnemyAttackSituation.Normal && !playerPostureBroken && Time.time >= nextInitiativeTime;
        if (gap > observationGap + CombatSettings.Current.EnemyDistanceMargin && (!canInitiate || gap > longestInitiativeDistance))
        {
            // 경계값 보정
            if (gap > maxStrafeGap)
                hasCheckedStrafe = false;
            attackSituation = EnemyAttackSituation.Normal;
            return canMove ? EnemyIntent.Chase(playerInfo.LastPosition, observationGap) : EnemyIntent.Hold();
        }

        // 공격 전 옆걸음은 한 번만 요청
        if (canStrafe && !hasCheckedStrafe && attackSituation == EnemyAttackSituation.Normal)
        {
            if (waitingInCloseCombat)
            {
                foreach (EnemyAttackData pattern in data.pattern)
                    if (pattern != null && pattern.IsRetreat && pattern.CanStartPattern(attackSituation) && CanRetreat(pattern, gap))
                        return CommitAttack(EnemyIntent.Attack(pattern));
            }

            hasCheckedStrafe = true;
            if (UnityEngine.Random.Range(0, 2) == 0)
                return EnemyIntent.Strafe(playerInfo.LastPosition);
        }

        if (waitingInCloseCombat)
            return EnemyIntent.Hold();

        EnemyAttackData attack = ChooseAttack(gap, attackSituation, out float approachGap);
        if (attack != null)
            return CommitAttack(EnemyIntent.Attack(attack));
        if (canMove && approachGap > 0f)
            return EnemyIntent.Chase(playerInfo.LastPosition, approachGap);
        return EnemyIntent.Hold();
    }

    //============ 반격 ============

    /// <summary>패링 후 플레이어가 복귀하면 그때의 거리에서 쓸 반격을 한 번 고른다.</summary>
    private EnemyIntent SelectCounterIntent(in EnemySenseInfo playerInfo)
    {
        float elapsed = Time.time - parryTime;
        if (elapsed >= data.Timeout)
        {
            ClearPlannedAttack();
            return EnemyIntent.Hold();
        }

        // 플레이어가 반동에서 복귀한 뒤 반격을 시작한다.
        CombatSettings settings = CombatSettings.Current;
        if (elapsed < settings.PlayerParriedRecoveryDuration + settings.CounterDefenseMargin
            || Player.Instance?.StateMachine?.CurrentState is PlayerAttackState { IsRebounding: true })
            return EnemyIntent.Hold();

        EnemyAttackData counter = ChooseAttack(playerInfo.Gap, EnemyAttackSituation.Counter, out _);
        if (counter != null)
            return CommitAttack(EnemyIntent.Counter(counter));

        ClearPlannedAttack();
        return EnemyIntent.Hold();
    }

    /// <summary>상대 검을 튕긴 시각을 기록해 패링 반응이 끝난 뒤 반격을 고르게 한다.</summary>
    public void QueueCounter() => parryTime = Time.time;

    //============ 방어 판단과 기록 ============

    private void ClearPlannedAttack()
    {
        parryTime = float.NegativeInfinity;
        skippedAttack = null;
    }

    /// <summary>적의 가드, 패링 결과를 기록</summary>
    public void RecordDefenseResult(DefenseType defense)
    {
        ClearPlannedAttack();
        Defense.RecordDefenseResult(defense);
        attackSituation = defense == DefenseType.Guard ? EnemyAttackSituation.AfterGuard : EnemyAttackSituation.Normal;
    }

    /// <summary>길을 찾지 못하면 다음 추격까지 잠시 대기</summary>
    public void FailChase()
    {
        ResetCombat();
        chaseRetryTime = Time.time + data.chaseRetryDelay;
    }


    //============ 공격 후보와 가중치 선택 ============

    /// <summary>현재 쓸 공격을 고르기</summary>
    private EnemyAttackData ChooseAttack(float gap, EnemyAttackSituation situation, out float approachGap)
    {
        approachGap = 0f;
        attackCandidates.Clear();

        bool isPlayerPostureBroken = IsPlayerPostureBroken;
        bool normalExchange = situation == EnemyAttackSituation.Normal && !isPlayerPostureBroken;
        bool waitingForInitiative = normalExchange && Time.time < nextInitiativeTime;
        foreach (EnemyAttackData attack in data.pattern)
        {
            //사용 불가 패턴들은 제외
            if (attack == null || !attack.CanStartPattern(situation))
                continue;
            if (normalExchange && attack == skippedAttack)
                continue;
            //플레이어의 체간이 무너졌으면 후퇴하지 않음
            if (isPlayerPostureBroken && attack.IsRetreat)
                continue;

            //지금 거리에서 못 쓰는 공격은 제외
            if (!IsInStartRange(attack, gap, normalExchange))
            {
                float startDistance = normalExchange ? attack.InitiativeDistance : attack.StartMaxDistance;
                if (gap > startDistance && !attack.IsRetreat)
                    approachGap = Mathf.Max(approachGap, startDistance);
                continue;
            }

            if (situation == EnemyAttackSituation.Counter && !attack.HasHitWindow)
                continue;

            if (waitingForInitiative && !attack.IsRetreat)
                continue;

            //후퇴할 공간이나 시간이 부족하면 제외
            if (attack.IsRetreat && !CanRetreat(attack, gap))
                continue;

            AddAttackCandidate(attack);
        }

        bool canApproach = normalExchange && skippedAttack == null && approachGap > 0f
            && attackCandidates.Count == 1 && !attackCandidates[0].IsRetreat;
        if (canApproach && UnityEngine.Random.Range(0, 2) == 0)
        {
            skippedAttack = attackCandidates[0];
            return null;
        }

        return PickAttackInCandidate();
    }

    /// <summary>공격 후보 추가</summary>
    private void AddAttackCandidate(EnemyAttackData attack)
    {
        bool repeatsLastMotion = IsLastMotion(attack);
        //직전 모션과 다른 후보가 나오면 그쪽 후보만 남김
        if (attackCandidates.Count > 0 && IsLastMotion(attackCandidates[0]) != repeatsLastMotion)
        {
            if (repeatsLastMotion)
                return;

            attackCandidates.Clear();
        }
        attackCandidates.Add(attack);
    }

    /// <summary>남은 후보에서 가중치로 하나만 뽑음</summary>
    private EnemyAttackData PickAttackInCandidate()
    {
        if (attackCandidates.Count == 0)
            return null;

        float totalWeight = 0f;
        foreach (EnemyAttackData attack in attackCandidates)
            totalWeight += attack.SelectionWeight;

        float roll = UnityEngine.Random.Range(0f, totalWeight);
        foreach (EnemyAttackData attack in attackCandidates)
        {
            roll -= attack.SelectionWeight;
            if (roll <= 0f)
                return attack;
        }

        return attackCandidates[attackCandidates.Count - 1];
    }

    /// <summary>데이터가 달라도 같은 애니메이션을 쓰면 직전 모션으로 봄</summary>
    private bool IsLastMotion(EnemyAttackData attack)
    {
        if (lastPattern == null)
            return false;

        if (attack.animationClip != null && lastPattern.animationClip != null)
            return attack.animationClip == lastPattern.animationClip;

        return attack.AnimationHash == lastPattern.AnimationHash;
    }

    //============ 후퇴 조건 ============

    /// <summary>뒤로 뛸 동작과 이동할 공간이 있는지 확인</summary>
    private bool CanRetreat(EnemyAttackData retreat, float playerGap) =>
        Time.time >= nextBackstepTime && retreat.RetreatMotionDistance > 0f
        && motor.GetAvailableRetreatDistance(playerGap) >= 2f;

    /// <summary>공격 시작 범위에 있는지 확인</summary>
    private bool IsInStartRange(EnemyAttackData attack, float gap, bool isInitiative) =>
        attack.IsInStartRange(gap, isInitiative) || CanStartInPlace(attack, gap);

    /// <summary>최소 거리보다 가까워도 근접 압박 범위 안에서 평타를 시작할 수 있는지 확인</summary>
    private bool CanStartInPlace(EnemyAttackData attack, float gap) =>
        gap <= data.CloseCombatDistance && gap <= attack.StartMaxDistance
        && attack.HasHitWindow && attack.Type == AttackType.Normal
        && attack.PatternType is EnemyAttackPatternType.Single or EnemyAttackPatternType.Combo or EnemyAttackPatternType.Delayed;

    //============ 공격 시작과 접촉 기록 ============

    /// <summary>준비한 계획을 정리하고 실행할 공격을 행동 의도로 반환</summary>
    private EnemyIntent CommitAttack(EnemyIntent intent)
    {
        ClearPlannedAttack();
        hasCheckedStrafe = false;
        Defense.ClearGuardCount();
        attackSituation = EnemyAttackSituation.Normal;
        return intent;
    }

    /// <summary>콤보의 첫 모션만 새 공격 패턴으로 기록</summary>
    public void AttackStart(EnemyAttackData attack)
    {
        //콤보 후속타는 새 패턴으로 기록하지 않음
        if (attack.PatternType == EnemyAttackPatternType.None)
            return;

        lastPattern = attack;
    }

    //============ 공격 종료와 후속 공방 ============

    internal void RecordSwingEnd() => nextInitiativeTime = Time.time + 1.5f;

    /// <summary>뒤점프가 끝나면 다음 뒤점프 가능 시각 설정</summary>
    public void FinishAttack()
    {
        if (lastPattern != null && lastPattern.IsRetreat)
            nextBackstepTime = Time.time + CombatSettings.Current.EnemyBackstepCooldown;
    }

    //============ 전투 초기화 ============

    /// <summary>적이 비활성화되면 공방 기록과 재사용 대기 시간을 초기화</summary>
    private void OnDisable()
    {
        ResetCombat();
        lastPattern = null;
        nextInitiativeTime = 0f;
        nextBackstepTime = 0f;
        chaseRetryTime = 0f;
    }

    /// <summary>현재 교전을 초기화</summary>
    public void ResetCombat()
    {
        ClearPlannedAttack();
        Defense?.Reset();

        hasCheckedStrafe = false;
        enemy?.StateMachine?.EnemyAttackState.ResetAttackContact();
        attackSituation = EnemyAttackSituation.Normal;
    }
}
