using System.Collections.Generic;
using UnityEngine;

/// <summary>AI의 의도 종류</summary>
public enum EnemyIntentType { HoldPosition, Chase, Strafe, Attack, Guard }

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

    private EnemyAttackSituation attackSituation = EnemyAttackSituation.Normal;
    private bool hasRequestedStrafe;
    // 일반 공격은 예약하지 않는다. 반격만 첫 타격이 들어갈 시각을 맞춰 기다린다.
    private EnemyAttackData pendingCounter;
    private float counterHitTime;
    private float counterExpiresAt;
    private float nextAttackTime;
    private float nextBackstepTime;
    private float chaseRetryTime;
    private float parryTime = float.NegativeInfinity;

    internal EnemyDefenseDecision Defense { get; private set; }

    private bool IsAttackReady => Time.time >= nextAttackTime;
    public bool IsWaitingToChooseCounter => parryTime >= 0f;
    public bool IsCounterAttack { get; private set; }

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
    }

    //============ 행동 의도 선택 ============

    /// <summary>현재 감지 값을 읽고 이번 프레임의 행동 의도를 반환</summary>
    public EnemyIntent SelectIntent(in EnemySenseInfo playerInfo, bool canMove = true)
    {
        //대상이 없으면 교전 초기화
        if (!playerInfo.HasPlayerPosition)
        {
            ResetCombat();
            return EnemyIntent.Hold();
        }

        bool waitToChase = Time.time < chaseRetryTime;
        //시야에서 놓치면 추격 또는 대기
        if (!playerInfo.CanSeePlayer)
        {
            ResetCombat();
            return waitToChase ? EnemyIntent.Hold() : EnemyIntent.Chase(playerInfo.LastPosition, data.combatRange);
        }

        // 패링으로 얻은 반격 기회는 한 번만 사용
        if (IsWaitingToChooseCounter || pendingCounter != null)
            return SelectCounterIntent(playerInfo);

        //공격보다 방어 판단이 우선
        if (Defense.GetIntent() is EnemyIntent defenseIntent)
            return defenseIntent;

        if (waitToChase)
            return EnemyIntent.Hold();

        return SelectCombatIntent(playerInfo, canMove);
    }

    //======================== 일반 교전과 공격 대기 =======================

    /// <summary>교전과 공격 대기 중 할 행동을 고름.</summary>
    private EnemyIntent SelectCombatIntent(in EnemySenseInfo playerInfo, bool canMove)
    {
        float gap = playerInfo.Gap;
        bool isClose = gap <= data.CloseCombatDistance;
        float observationGap = motor.ObservationGap;
        float maxStrafeGap = observationGap + data.strafeChaseMargin;

        // 약간 멀리 있을 때 strafe
        if (!isClose && canMove && motor.IsStrafing && gap <= maxStrafeGap)
            return EnemyIntent.Strafe(playerInfo.LastPosition);

        if (gap > observationGap + CombatSettings.Current.EnemyDistanceMargin)
        {
            // 경계값 보정
            if (gap > maxStrafeGap)
                hasRequestedStrafe = false;
            attackSituation = EnemyAttackSituation.Normal;
            return canMove ? EnemyIntent.Chase(playerInfo.LastPosition, observationGap) : EnemyIntent.Hold();
        }

        // 공격 전 옆걸음은 한 번만 요청
        if (!isClose && canMove && !hasRequestedStrafe && attackSituation == EnemyAttackSituation.Normal
            && (Player.Instance == null || !Player.Instance.Stats.IsPostureBroken))
        {
            hasRequestedStrafe = true;
            return EnemyIntent.Strafe(playerInfo.LastPosition);
        }

        if (!IsAttackReady)
            return EnemyIntent.Hold();

        EnemyAttackData attack = ChooseAttack(gap, attackSituation, out float approachGap);
        if (attack != null)
            return CommitAttack(attack);
        if (canMove && approachGap > 0f)
            return EnemyIntent.Chase(playerInfo.LastPosition, approachGap);
        return EnemyIntent.Hold();
    }

    //============ 반격 ============

    /// <summary>패링 후 반격 하나를 예약하고, 시작할 때까지 그 기술의 사거리가 유지된 경우에만 실행한다.</summary>
    private EnemyIntent SelectCounterIntent(in EnemySenseInfo playerInfo)
    {
        if (IsWaitingToChooseCounter)
        {
            CombatSettings settings = CombatSettings.Current;
            if (Time.time < parryTime + settings.EnemyParryReactionDuration)
                return EnemyIntent.Hold();

            float hitTime = parryTime + settings.PlayerParriedRecoveryDuration + settings.CounterDefenseMargin;
            parryTime = float.NegativeInfinity;
            EnemyAttackData attack = ChooseAttack(playerInfo.Gap, EnemyAttackSituation.Counter, out _);
            if (attack == null)
                return EnemyIntent.Hold();

            // 플레이어의 반동 복귀에 맞춰 첫 타격이 오도록 시작을 늦춘다.
            pendingCounter = attack;
            counterHitTime = hitTime;
            counterExpiresAt = Time.time + data.Timeout;
            nextAttackTime = Mathf.Max(Time.time, hitTime - attack.GetStartupTime());
        }

        EnemyAttackData counter = pendingCounter;
        if (Time.time >= counterExpiresAt || !IsInStartRange(counter, playerInfo.Gap)
            || (counter.IsRetreat && !CanRetreat(counter, playerInfo.Gap)))
        {
            // 기회를 놓쳤다면 다른 반격으로 바꾸지 않기
            nextAttackTime = Mathf.Max(nextAttackTime, counterHitTime);
            pendingCounter = null;
            return EnemyIntent.Hold();
        }
        return IsAttackReady ? CommitAttack(counter) : EnemyIntent.Hold();
    }

    /// <summary>상대 검을 튕긴 시각을 기록해 패링 반응이 끝난 뒤 반격을 고르게 한다.</summary>
    public void QueueCounter() => parryTime = Time.time;

    //============ 방어 판단과 기록 ============

    private void ClearCounter()
    {
        pendingCounter = null;
        parryTime = float.NegativeInfinity;
    }

    /// <summary>적의 가드, 패링 결과를 기록</summary>
    public void RecordDefenseResult(DefenseType defense)
    {
        ClearCounter();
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

        Player player = Player.Instance;
        bool isPlayerPostureBroken = player != null && player.Stats.IsPostureBroken;
        foreach (EnemyAttackData attack in data.pattern)
        {
            //사용 불가 패턴들은 제외
            if (attack == null || !attack.CanStartPattern(situation))
                continue;
            //플레이어의 체간이 무너졌으면 후퇴하지 않음
            if (isPlayerPostureBroken && attack.IsRetreat)
                continue;

            //지금 거리에서 못 쓰는 공격은 제외
            if (!IsInStartRange(attack, gap))
            {
                if (gap > attack.StartMaxDistance && !attack.IsRetreat)
                    approachGap = Mathf.Max(approachGap, attack.defaultStartDistance);
                continue;
            }

            //후퇴할 공간이나 시간이 부족하면 제외
            if (attack.IsRetreat && !CanRetreat(attack, gap))
                continue;

            AddAttackCandidate(attack);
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
        Time.time >= nextBackstepTime && motor.GetRetreatDistanceRatio(playerGap, retreat.RetreatMotionDistance) >= 1f;

    /// <summary>공격 시작 범위에 있는지 확인</summary>
    private bool IsInStartRange(EnemyAttackData attack, float gap) =>
        attack.IsInStartRange(gap) || CanStartInPlace(attack, gap);

    /// <summary>최소 거리보다 가까워도 근접 압박 범위 안에서 평타를 시작할 수 있는지 확인</summary>
    private bool CanStartInPlace(EnemyAttackData attack, float gap) =>
        gap <= data.CloseCombatDistance && gap <= attack.StartMaxDistance
        && attack.HasHitWindow && attack.Type == AttackType.Normal
        && attack.PatternType is EnemyAttackPatternType.Single or EnemyAttackPatternType.Combo or EnemyAttackPatternType.Delayed;

    //============ 공격 시작과 접촉 기록 ============

    /// <summary>준비한 계획을 정리하고 실행할 공격을 행동 의도로 반환</summary>
    private EnemyIntent CommitAttack(EnemyAttackData attack)
    {
        IsCounterAttack = pendingCounter != null;
        ClearCounter();
        hasRequestedStrafe = false;
        Defense.ClearGuardCount();
        attackSituation = EnemyAttackSituation.Normal;
        return EnemyIntent.Attack(attack);
    }

    /// <summary>콤보의 첫 모션만 새 공격 패턴으로 기록한다.</summary>
    public void AttackStart(EnemyAttackData attack, bool startsPattern)
    {
        //콤보 후속타는 새 패턴으로 기록하지 않음
        if (!startsPattern)
        {
            IsCounterAttack = false;
            return;
        }

        if (attack.PatternType == EnemyAttackPatternType.None)
            return;

        lastPattern = attack;
    }

    //============ 공격 종료와 후속 공방 ============

    /// <summary>공격 종료 결과를 기록하고 다음 교전을 준비</summary>
    public void FinishAttack(bool completed)
    {
        if (completed && lastPattern != null && lastPattern.IsRetreat)
            nextBackstepTime = Time.time + CombatSettings.Current.EnemyBackstepCooldown;
        IsCounterAttack = false;
    }

    //============ 전투 초기화 ============

    /// <summary>적이 비활성화되면 공방 기록과 재사용 대기 시간을 초기화</summary>
    private void OnDisable()
    {
        ResetCombat();
        lastPattern = null;
        nextBackstepTime = 0f;
        chaseRetryTime = 0f;
    }

    /// <summary>준비한 공격·방어·거리 유지 계획을 비워 현재 교전을 초기화</summary>
    public void ResetCombat()
    {
        ClearCounter();
        nextAttackTime = Time.time;
        Defense?.Reset();

        hasRequestedStrafe = false;
        IsCounterAttack = false;
        // 공격 도중 비활성화될 때는 공격 상태를 나가지 않아도 접촉 기록을 비운다.
        enemy?.StateMachine?.EnemyAttackState.ResetAttackContact();
        attackSituation = EnemyAttackSituation.Normal;
    }
}
