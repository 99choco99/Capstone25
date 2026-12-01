using System.Collections.Generic;
using UnityEngine;

/// <summary>AI의 의도 종류</summary>
public enum EnemyIntentType { HoldPosition, Chase, Space, Strafe, Attack, Guard }

/// <summary>AI의 의도 정보</summary>
public readonly struct EnemyIntent
{
    public EnemyIntentType Type { get; }
    public Vector3 TargetPosition { get; }
    public EnemyAttackData AttackData { get; }
    public DefenseType Defense { get; }

    private EnemyIntent(EnemyIntentType type, Vector3 targetPosition = default, EnemyAttackData attack = null, DefenseType defense = DefenseType.None)
    {
        Type = type;
        TargetPosition = targetPosition;
        AttackData = attack;
        Defense = defense;
    }

    public static EnemyIntent Hold() => new(EnemyIntentType.HoldPosition);
    public static EnemyIntent Chase(Vector3 position) => new(EnemyIntentType.Chase, position);
    public static EnemyIntent Space(Vector3 position) => new(EnemyIntentType.Space, position);
    public static EnemyIntent Strafe(Vector3 position) => new(EnemyIntentType.Strafe, position);
    public static EnemyIntent Attack(EnemyAttackData attack) => new(EnemyIntentType.Attack, default, attack);
    public static EnemyIntent Guard(DefenseType defense) => new(EnemyIntentType.Guard, default, null, defense);
}

/// <summary>다음 행동을 결정하는 AI 두뇌</summary>
[RequireComponent(typeof(EnemyAttackObserver))]
public class EnemyAIController : MonoBehaviour
{
    private const EnemyAttackSituation CounterSituations = EnemyAttackSituation.AfterParry
        | EnemyAttackSituation.Counter;

    private Enemy enemy;
    private EnemyMotor motor;
    private EnemyData data;

    private readonly EnemySpacingPlan spacingPlan = new();
    private readonly EnemyAttackPlan attackPlan = new();
    private readonly EnemyAttackDecision attackDecision = new();
    private readonly List<(EnemyAttackData Attack, float Weight)> attackCandidates = new();

    private EnemyAttackData lastPattern;
    private bool canUseReboundAttacks;

    private bool isInCombatRange;
    private EnemyAttackSituation attackSituation = EnemyAttackSituation.Neutral;
    private float nextAttackTime;
    private float chaseRetryTime;
    private float parryTime = float.NegativeInfinity;

    internal EnemyDefenseDecision Defense { get; private set; }

    private bool IsAttackReady => Time.time >= nextAttackTime;
    public bool HasPendingCounter => parryTime >= 0f;
    public bool IsCounterAttack { get; private set; }

    public float StrafeDistance => spacingPlan.DesiredDistance ?? PlannedAttackStartDistance ?? data.observationDistance;
    public float StopDistance => PlannedAttackStartDistance ?? data.combatRange;
    public bool IsBurstApproach => attackPlan.Attack != null && IsApproachAttack(attackPlan.Attack);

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
    public EnemyIntent SelectIntent(in EnemyTargetInfo target, bool canMove = true)
    {
        //대상이 없으면 교전 초기화
        if (!target.HasTarget)
        {
            ResetCombat();
            return EnemyIntent.Hold();
        }

        bool waitToChase = Time.time < chaseRetryTime;
        //시야에서 놓치면 추격 또는 대기
        if (!target.CanSeeTarget)
        {
            ResetCombat();
            return waitToChase ? EnemyIntent.Hold() : EnemyIntent.Chase(target.TargetPosition);
        }

        UpdateCombatRangeState(target.Distance);

        // 패링으로 얻은 반격 기회는 한 번만 사용한다. 일반 공격의 추격·재선택 경로에는 넣지 않는다.
        if (HasPendingCounter || attackPlan.CounterHitTime.HasValue)
            return SelectCounterIntent(target);

        //지금 상황에 맞지 않는 공격 예약은 취소
        if (attackPlan.Attack != null && !CanUseAttack(attackPlan.Attack, attackSituation))
            attackPlan.Clear();

        //가드를 선택하면 공격 계획은 취소
        if (Defense.GetIntent() is EnemyIntent defenseIntent)
        {
            ClearPlan();
            return defenseIntent;
        }

        if (waitToChase)
            return EnemyIntent.Hold();

        //거리를 어떻게 유지할지
        spacingPlan.UpdateSpacing(data, target.Distance);

        if (spacingPlan.HasMovePlan)
            return canMove ? EnemyIntent.Space(target.TargetPosition) : EnemyIntent.Hold();

        return SelectCombatIntent(target, canMove);
    }

    /// <summary>진입 거리와 이탈 거리를 나눠 교전 여부를 갱신</summary>
    private void UpdateCombatRangeState(float currentDistance)
    {
        // 경계 밖으로 밀렸다가 돌아와도 반격 취소 때 정한 다음 공격 시각은 유지한다.
        float distanceLimit = isInCombatRange
            ? data.combatRange * data.combatExitRangeMultiplier : data.combatRange;
        isInCombatRange = currentDistance <= distanceLimit;
    }



    //======================== 일반 교전과 공격 대기 =======================

    /// <summary>교전과 공격 대기 중 할 행동을 고름.</summary>
    private EnemyIntent SelectCombatIntent(in EnemyTargetInfo target, bool canMove)
    {
        float currentDistance = target.Distance;
        bool keepDistance = spacingPlan.DesiredDistance.HasValue;
        //공격할 준비가 됐는지?
        if (IsAttackReady)
        {
            if (SelectAttackIntent(target, canMove) is EnemyIntent attackIntent)
                return attackIntent;
        }
        else if (!keepDistance && currentDistance <= data.ClosePressureDistance)
            return EnemyIntent.Hold();

        if (!canMove)
            return EnemyIntent.Hold();

        //유지할 거리가 있으면 공격 대기
        if (keepDistance)
            return SelectWaitMove(target);

        //교전 거리 밖
        if (!isInCombatRange || currentDistance >= data.rangedAttackDistance)
            return EnemyIntent.Chase(target.TargetPosition);

        //교전 거리 안
        StartSpacing(currentDistance);
        return spacingPlan.HasMovePlan
            ? EnemyIntent.Space(target.TargetPosition)
            : EnemyIntent.Strafe(target.TargetPosition);
    }

    /// <summary>공격 쪽 행동만 판단</summary>
    private EnemyIntent? SelectAttackIntent(in EnemyTargetInfo target, bool canMove)
    {
        //예약한 공격이 없으면 새로 선택
        if (attackPlan.Attack == null)
        {
            float distance = target.Distance;
            //지금 쓸 수 있는 공격이면 바로 시작
            EnemyAttackData attack = ChooseAttack(distance, attackSituation);
            if (attack != null)
                return CommitAttack(attack);

            //지금 못 때리면 접근해서 쓸 공격을 예약
            if (!canMove || !PlanAttack(distance))
                return null;
        }

        //예약한 공격의 시작 조건을 확인
        spacingPlan.Clear();
        return FollowAttackPlan(target);
    }

    //============ 반격 ============

    /// <summary>패링 후 반격 하나를 예약하고, 시작할 때까지 그 기술의 사거리가 유지된 경우에만 실행한다.</summary>
    private EnemyIntent SelectCounterIntent(in EnemyTargetInfo target)
    {
        if (HasPendingCounter)
        {
            CombatSettings settings = CombatSettings.Current;
            if (Time.time < parryTime + settings.EnemyParryReactionDuration)
                return EnemyIntent.Hold();

            float hitTime = parryTime + settings.PlayerParriedRecoveryDuration + settings.CounterDefenseMargin;
            parryTime = float.NegativeInfinity;
            EnemyAttackData attack = ChooseAttack(target.Distance, CounterSituations);
            if (attack == null)
                return SelectWaitMove(target);

            // 빠른 모션이라도 플레이어의 반동 복귀에 맞춰 첫 타격이 오도록 시작을 늦춘다.
            attackPlan.SetAttack(attack, data.Timeout, hitTime);
            nextAttackTime = Mathf.Max(Time.time, hitTime - attack.GetStartupTime());
        }

        EnemyAttackData counter = attackPlan.Attack;
        if (Time.time >= attackPlan.EndTime || !IsInStartRange(counter, target.Distance)
            || (counter == data.retreat && !CanRetreat()))
        {
            // 기회를 놓쳤다면 다른 반격으로 바꾸지 않는다. 원래 첫 타격 시각 전에는 일반 공격도 재개하지 않는다.
            nextAttackTime = Mathf.Max(nextAttackTime, attackPlan.CounterHitTime.Value);
            attackPlan.Clear();
            return EnemyIntent.Hold();
        }
        return IsAttackReady ? CommitAttack(counter) : EnemyIntent.Hold();
    }

    /// <summary>상대 검을 튕긴 시각을 기록해 패링 반응이 끝난 뒤 반격을 고르게 한다.</summary>
    public void QueueCounter() => parryTime = Time.time;

    //============ 방어 판단과 기록 ============

    /// <summary>거리 유지와 공격·반격 예약을 비움</summary>
    private void ClearPlan()
    {
        spacingPlan.Clear();
        attackPlan.Clear();
        parryTime = float.NegativeInfinity;
    }

    /// <summary>적의 가드·패링 결과를 기록하고 다음 공격을 고를 상황을 갱신</summary>
    public void RecordDefenseResult(DefenseType defense)
    {
        ClearPlan();
        attackDecision.RecordDefenseResult(defense);
        canUseReboundAttacks = false;
        Defense.RecordDefenseResult(defense);

        attackSituation = defense == DefenseType.NormalGuard ? EnemyAttackSituation.AfterBlock : EnemyAttackSituation.Neutral;
    }

    //============ 공방 중 거리 유지와 재진입 ============

    /// <summary>간격을 벌릴 시간을 정하고 첫 행동을 갱신</summary>
    private void StartSpacing(float currentDistance)
    {
        float desiredDistance = data.observationDistance;
        float spacingTime = Mathf.Max(data.maxStrafeTime, motor.EstimateSpacingTime(desiredDistance - currentDistance));
        spacingPlan.SetMovePlan(desiredDistance, spacingTime);
        spacingPlan.UpdateSpacing(data, currentDistance);
    }

    /// <summary>대기 중 추격과 옆걸음 중 하나를 선택</summary>
    private EnemyIntent SelectWaitMove(in EnemyTargetInfo target)
    {
        if (target.Distance >= data.rangedAttackDistance)
            return EnemyIntent.Chase(target.TargetPosition);

        return EnemyIntent.Strafe(target.TargetPosition);
    }

    /// <summary>길을 찾지 못하면 공방 계획을 비우고 다음 추격까지 잠시 대기</summary>
    public void FailChase()
    {
        ResetCombat();
        chaseRetryTime = Time.time + Mathf.Max(0.1f, data.chaseRetryDelay);
    }


    //============ 공격 후보와 가중치 선택 ============

    /// <summary>현재 쓸 공격을 고르기</summary>
    private EnemyAttackData ChooseAttack(float distance, EnemyAttackSituation situation, EnemyAttackData skipAttack = null)
    {
        attackCandidates.Clear();
        attackDecision.SetScaledDistance(distance / data.DistanceScale);

        Player player = Player.Instance;
        bool isPlayerPostureBroken = player != null && player.Stats.IsPostureBroken;
        foreach (EnemyAttackData attack in data.pattern)
        {
            //사용 불가 패턴들은 제외
            if (attack == skipAttack || !CanBeCandidate(attack, situation))
                continue;
            //플레이어의 체간이 무너졌으면 후퇴하지 않음
            if (isPlayerPostureBroken && attack.PatternType == EnemyAttackPatternType.Retreat)
                continue;

            //지금 거리에서 못 쓰는 공격은 제외
            if (!IsInStartRange(attack, distance))
                continue;

            //후퇴할 공간이나 시간이 부족하면 제외
            if (attack == data.retreat && !CanRetreat())
                continue;
            if (attackDecision.BackstepCheck(attack) && !CanChooseBackstep())
                continue;

            float weight = attackDecision.GetWeight(attack, distance);
            AddAttackCandidate(attack, weight);
        }

        return PickAttackInCandidate();
    }

    /// <summary>제한 시간 안에 시작 거리까지 다가갈 수 있는 공격을 하나 예약</summary>
    private bool PlanAttack(float distance)
    {
        attackCandidates.Clear();
        float maxApproachDistance = data.chaseSpeed * data.Timeout;
        foreach (EnemyAttackData attack in data.pattern)
        {
            if (!CanBeCandidate(attack, attackSituation) || attack.PatternType == EnemyAttackPatternType.Retreat)
                continue;

            //준비 시간 안에 접근할 수 있는 공격만 비교
            float rangeGap = distance - attack.StartMaxDistance;
            bool canReachStartRange = rangeGap > 0f && rangeGap <= maxApproachDistance;
            if (!canReachStartRange)
                continue;

            AddAttackCandidate(attack, attack.SelectionWeight);
        }

        EnemyAttackData selectedAttack = PickAttackInCandidate();
        if (selectedAttack == null)
            return false;

        attackPlan.SetAttack(selectedAttack, data.Timeout);
        return true;
    }

    /// <summary>공격 후보 추가</summary>
    private void AddAttackCandidate(EnemyAttackData attack, float weight)
    {
        bool repeatsLastMotion = IsLastMotion(attack);
        //직전 모션과 다른 후보가 나오면 그쪽 후보만 남김
        if (attackCandidates.Count > 0 && IsLastMotion(attackCandidates[0].Attack) != repeatsLastMotion)
        {
            if (repeatsLastMotion)
                return;

            attackCandidates.Clear();
        }
        attackCandidates.Add((attack, weight));
    }

    /// <summary>남은 후보에서 가중치로 하나만 뽑음</summary>
    private EnemyAttackData PickAttackInCandidate()
    {
        if (attackCandidates.Count == 0)
            return null;

        float totalWeight = 0f;
        foreach (var candidate in attackCandidates)
            totalWeight += candidate.Weight;

        float roll = UnityEngine.Random.Range(0f, totalWeight);
        foreach ((EnemyAttackData attack, float weight) in attackCandidates)
        {
            roll -= weight;
            if (roll <= 0f)
                return attack;
        }

        return attackCandidates[attackCandidates.Count - 1].Attack;
    }

    /// <summary>후보에 넣을 수 있는 공격인지 확인</summary>
    private bool CanBeCandidate(EnemyAttackData attack, EnemyAttackSituation situation) =>
        attack != null
        && attack.PatternType != EnemyAttackPatternType.None
        && attack.SelectionWeight > 0f
        && CanUseAttack(attack, situation);

    /// <summary>현재 상황에서 이 공격을 선택할 수 있는지 확인</summary>
    private bool CanUseAttack(EnemyAttackData attack, EnemyAttackSituation situation)
    {
        if (canUseReboundAttacks && situation == EnemyAttackSituation.Neutral)
            situation |= EnemyAttackSituation.AfterParry;

        return attack.CanUseInSituation(situation);
    }

    /// <summary>상대와의 거리를 좁히는 돌진·접근 패턴인지 확인</summary>
    private static bool IsApproachAttack(EnemyAttackData attack) => attack.PatternType is EnemyAttackPatternType.Rush or EnemyAttackPatternType.Approach;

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
    private bool CanRetreat()
    {
        EnemyAttackData retreat = data.retreat;
        return retreat != null && retreat.RetreatClipDistance > 0f
            && motor.GetAvailableRetreatDistance(retreat.RetreatDistance) >= data.minimumRetreatJumpDistance;
    }

    /// <summary>평소 뒷점프는 가까운 거리에서 공간과 재사용 시간이 충분할 때만 선택</summary>
    private bool CanChooseBackstep() =>
        attackDecision.CanTryBackstep() && motor != null && motor.HasRetreatSpace(2f * data.DistanceScale);

    //============ 공격 준비와 거리 접근 ============

    /// <summary>정해둔 공격을 시작할지, 더 접근할지, 다른 공격을 고를지 결정</summary>
    private EnemyIntent FollowAttackPlan(in EnemyTargetInfo target)
    {
        EnemyAttackData plannedAttack = attackPlan.Attack;
        float distance = target.Distance;
        bool canStart = IsInStartRange(plannedAttack, distance);

        //거리가 너무 가까운 경우
        if (!canStart && distance < plannedAttack.StartMinDistance)
            return SelectReplacementAttack(distance);

        //일반 접근은 사거리에 도착하면 공격
        bool timedOut = !canStart && Time.time >= attackPlan.EndTime;
        if (timedOut || (plannedAttack == data.retreat && !CanRetreat()))
            return SelectReplacementAttack(distance, true);

        if (canStart)
            return CommitAttack(plannedAttack);

        //거리가 먼 경우
        float rangeGap = distance - plannedAttack.StartMaxDistance;
        if (!attackPlan.CheckApproach(rangeGap, CombatSettings.Current.EnemyDistanceTolerance, data.approachRetryDelay))
            return SelectReplacementAttack(distance, true);

        return EnemyIntent.Chase(target.TargetPosition);
    }

    /// <summary>공격을 즉시 다른것으로 대체 선택</summary>
    private EnemyIntent SelectReplacementAttack(float distance, bool planFailed = false)
    {
        //실패한 공격은 이번 선택에서만 제외
        EnemyAttackData skipAttack = planFailed ? attackPlan.Attack : null;

        //지금 거리에서 재선택
        attackPlan.Clear();
        EnemyAttackData attack = ChooseAttack(distance, attackSituation, skipAttack);
        if (attack != null)
            return CommitAttack(attack);

        //대체 공격도 없고 준비에 실패했으면 거리 조절
        if (planFailed)
        {
            StartSpacing(distance);
            attackSituation = EnemyAttackSituation.Neutral;
        }

        return EnemyIntent.Hold();
    }

    /// <summary>예약한 공격이 있을 때만 그 공격의 시작 범위 안에서 목표 거리를 구함</summary>
    private float? PlannedAttackStartDistance
    {
        get
        {
            EnemyAttackData attack = attackPlan.Attack;
            if (attack == null)
                return null;

            return Mathf.Clamp(Mathf.Max(data.minimumApproachDistance, attack.PreferredStartDistance), attack.StartMinDistance, attack.StartMaxDistance);
        }
    }

    /// <summary>공격 시작 범위에 있는지 확인</summary>
    private bool IsInStartRange(EnemyAttackData attack, float distance) => attack.IsInStartRange(distance) || CanStartInPlace(attack, distance);

    /// <summary>최소 거리보다 가까워도 근접 압박 범위 안에서 평타를 시작할 수 있는지 확인</summary>
    private bool CanStartInPlace(EnemyAttackData attack, float distance) =>
        distance <= data.ClosePressureDistance && distance <= attack.StartMaxDistance
        && attack.HasHitWindow && attack.Type == AttackType.Normal
        && attack.PatternType is EnemyAttackPatternType.Single or EnemyAttackPatternType.Combo or EnemyAttackPatternType.Delayed;

    //============ 공격 시작과 접촉 기록 ============

    /// <summary>준비한 계획을 정리하고 실행할 공격을 행동 의도로 반환</summary>
    private EnemyIntent CommitAttack(EnemyAttackData attack)
    {
        IsCounterAttack = attackPlan.CounterHitTime.HasValue;
        ClearPlan();
        Defense.ClearGuardCount();
        attackSituation = EnemyAttackSituation.Neutral;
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

        attackDecision.RecordAttackStart(attack);
        lastPattern = attack;
    }

    //============ 공격 종료와 후속 공방 ============

    /// <summary>공격 종료 결과를 기록하고 다음 교전을 준비</summary>
    public void FinishAttack(bool completed, bool rebounded)
    {
        EnemyTargetInfo target = enemy.Sense.CurrentTargetInfo;
        attackDecision.RecordAttackEnd(completed, rebounded);

        //예약된 공격이 없으면 이번 공격 결과로 다음 교전을 준비
        bool canPlanPostAttack = completed && target.HasTarget && target.CanSeeTarget
            && !HasPendingCounter && attackPlan.Attack == null;
        IsCounterAttack = false;
        if (canPlanPostAttack)
        {
            canUseReboundAttacks = rebounded;
            spacingPlan.HoldDistance(target.Distance);
        }
        else
            spacingPlan.Clear();
    }

    //============ 전투 초기화 ============

    /// <summary>적이 비활성화되면 공방 기록과 재사용 대기 시간을 초기화</summary>
    private void OnDisable()
    {
        ResetCombat();
        lastPattern = null;
        attackDecision.ResetCooldowns();
        chaseRetryTime = 0f;
    }

    /// <summary>준비한 공격·방어·거리 유지 계획을 비워 현재 교전을 초기화</summary>
    public void ResetCombat()
    {
        ClearPlan();
        nextAttackTime = Time.time;
        canUseReboundAttacks = false;
        attackDecision.ResetExchange();
        Defense?.Reset();

        isInCombatRange = false;
        IsCounterAttack = false;
        // 공격 도중 비활성화될 때는 공격 상태를 나가지 않아도 접촉 기록을 비운다.
        enemy?.StateMachine?.EnemyAttackState.ResetAttackContact();
        attackSituation = EnemyAttackSituation.Neutral;
    }

    /// <summary>피격이 끝나면 공방 계획을 비우고 다음 공격 판단을 허용</summary>
    public void FinishHit()
    {
        ResetCombat();
    }
}
