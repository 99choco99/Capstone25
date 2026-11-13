using UnityEngine;
using UnityEngine.Playables;
using System;

[RequireComponent(typeof(EnemyAIController), typeof(EnemyMotor), typeof(EnemyStats))]
[RequireComponent(typeof(EnemyCombat), typeof(EnemySense), typeof(EnemyAttackObserver))]
public class Enemy : MonoBehaviour
{
    [SerializeField] private Transform lockOnPoint;
    public Transform LockOnPoint => lockOnPoint;
    public bool IsDead => Stats.IsDead;

    public EnemyAIController AIController { get; private set; }
    public EnemyMotor Motor { get; private set; }
    public EnemyStats Stats { get; private set; }

    public EnemyCombat Combat { get; private set; }
    public EnemySense Sense { get; private set; }
    public EnemyAttackObserver AttackObserver { get; private set; }
    [field: Header("Combat")]
    [field: SerializeField] public AnimationController AnimationController { get; private set; }

    public EnemyStateMachine StateMachine { get; private set; }

    /// <summary>체력 소진·체간 붕괴로 새 인살 기회가 열린 적을 전달합니다.</summary>
    public static event Action<Enemy> OnDeathblowReady;

    private EnemyDeathHandler deathHandler;
    private bool levelScalingCaptured;
    private bool wasEngaged;

    /// <summary>
    /// 인살을 받을 수 있는 상태
    /// </summary>
    public bool IsDeathblowReady => StateMachine != null && StateMachine.CurrentState is EnemyGroggyState;

    /// <summary>
    /// 인살을 받고 있는 상태
    /// </summary>
    public bool IsBeingExecuted => StateMachine != null && StateMachine.CurrentState is EnemyExecuteState;

    public bool IsReturningHome => StateMachine != null && StateMachine.CurrentState is EnemyReturnState;

    internal bool CanBeDeathblowTarget => StateMachine != null && !IsDead && !IsBeingExecuted && !IsReturningHome;

    /// <summary>공격 전진 보정과 접촉 후 밀림에 공통으로 적용하는 대상 조건.</summary>
    internal bool CanBeAttackMovementTarget => isActiveAndEnabled
        && !Stats.IsDead
        && !Stats.IsHealthDepleted
        && !Stats.IsPostureBroken
        && !Stats.IsInvincible;

    [Header("귀환")]
    [Tooltip("플레이어를 놓치면 생성 위치로 돌아갑니다. 기존 일반 적 프리팹에만 사용합니다.")]
    [SerializeField] private bool returnToSpawn;
    public Vector3 SpawnPosition { get; private set; }
    public Quaternion SpawnRotation { get; private set; }

    [Header("인살 Timeline")]
    [Tooltip("목숨이 남을 때 사용하는 정면 인살 Timeline")]
    [SerializeField] private PlayableAsset nonFinalDeathblowTimeline;
    [Tooltip("정면 인살 Timeline")]
    [SerializeField] private PlayableAsset frontDeathblowTimeline;
    [Tooltip("후방 인살 Timeline")]
    [SerializeField] private PlayableAsset behindDeathblowTimeline;

    private void Awake()
    {
        AIController = GetComponent<EnemyAIController>();
        Motor = GetComponent<EnemyMotor>();
        Stats = GetComponent<EnemyStats>();
        Combat = GetComponent<EnemyCombat>();
        Sense = GetComponent<EnemySense>();
        AttackObserver = GetComponent<EnemyAttackObserver>();

        // 최초 생성 위치를 기억합니다. 비활성화 후 다시 켜져도 귀환 위치는 유지합니다.
        SpawnPosition = transform.position;
        SpawnRotation = transform.rotation;
        StateMachine = new EnemyStateMachine(this);
        deathHandler = new EnemyDeathHandler(this);
    }

    private void Start()
    {
        if (StateMachine.CurrentState == null)
            StateMachine.TransitionTo(StateMachine.EnemyGroundedState);
    }

    private void OnEnable()
    {
        Stats.OnDamage += HandleDamage;
        Stats.OnHealthDepleted += EnterGroggy;
        Stats.OnPostureBroken += EnterGroggy;
        Stats.OnDeath += deathHandler.HandleDeath;
    }

    private void OnDisable()
    {
        wasEngaged = false;
        Stats.OnDamage -= HandleDamage;
        Stats.OnHealthDepleted -= EnterGroggy;
        Stats.OnPostureBroken -= EnterGroggy;
        Stats.OnDeath -= deathHandler.HandleDeath;
    }

    private void Update()
    {
        StateMachine.Tick();

        if (!returnToSpawn || Stats.IsDead || IsBeingExecuted || IsReturningHome)
            return;

        // 처음부터 대기하던 적은 제외하고, 교전했던 적이 대상을 잊었을 때만 귀환합니다.
        if (Sense.IsAlerted)
            wasEngaged = true;
        else if (wasEngaged)
            TryReturnToSpawn();
    }

    /// <summary>대상 기억 만료 또는 추격 실패 시 귀환 상태로 전환합니다. 피격·그로기·인살은 중단하지 않습니다.</summary>
    internal bool TryReturnToSpawn()
    {
        if (!returnToSpawn || IsReturningHome || Stats.IsDead || Stats.IsHealthDepleted || Stats.IsPostureBroken
            || IsBeingExecuted || StateMachine.CurrentState == null || StateMachine.CurrentState is EnemyHitState)
            return false;

        wasEngaged = false;
        Sense.ForgetTarget();
        StateMachine.TransitionTo(StateMachine.EnemyReturnState);
        return true;
    }

    // EnemyStats의 Awake 시점에 호출하므로 Enemy.Awake의 실행 순서에 의존하지 않습니다.
    internal void InitializeLevelScaling(EnemyStats stats)
    {
        stats.ApplyPlayerLevelScaling(DataManager.Instance.PlayerData?.level ?? PlayerGrowthSettings.Current.InitialLevel);
    }

    public void CapturePlayerLevel()
    {
        if (levelScalingCaptured)
            return;

        int playerLevel = Player.Instance?.Stats?.Level
            ?? DataManager.Instance.PlayerData?.level
            ?? PlayerGrowthSettings.Current.InitialLevel;
        Stats.ApplyPlayerLevelScaling(Mathf.Max(1, playerLevel));
        levelScalingCaptured = true;
    }

    public void ReleasePlayerLevel() => levelScalingCaptured = false;

    /// <summary>
    /// 피격시 호출되는 함수
    /// </summary>
    private void HandleDamage(DamageResult result)
    {
        // LivingEntity.OnDamage의 승인 결과를 받되, 피해로 발생한 사망·그로기는 유지합니다.
        if (Stats.IsDead || Stats.IsHealthDepleted || Stats.IsPostureBroken)
            return;

        AIController.RecordDefenseResult(
            result.DefenseType,
            Vector3.Dot(transform.right, result.HitPoint - transform.position));

        if (result.Request.Attacker != null)
        {
            Sense.Alert(result.Request.Attacker.transform.position);
        }
        StateMachine.CurrentState?.OnHit(result);
        Motor.StartKnockback(result);
    }

    /// <summary>
    /// HP가 0이 됐을 때 호출되는 함수
    /// 체간 붕괴시 호출되는 함수
    /// Groggy 전환
    /// </summary>
    private void EnterGroggy()
    {
        if (Stats.IsDead
            || StateMachine == null
            || IsBeingExecuted
            || StateMachine.CurrentState == StateMachine.EnemyGroggyState)
        {
            return;
        }

        AIController.ResetCombatContext();
        StateMachine.TransitionTo(StateMachine.EnemyGroggyState);
        OnDeathblowReady?.Invoke(this);
    }


    /// <summary>인살 접근 방향에 맞는 Timeline을 반환</summary>
    public PlayableAsset GetExecutionTimeline(DeathblowDirection approach)
    {
        if (approach == DeathblowDirection.Front && Stats.CurrentLife > 1 && nonFinalDeathblowTimeline != null)
        {
            return nonFinalDeathblowTimeline;
        }

        return approach == DeathblowDirection.Front ? frontDeathblowTimeline : behindDeathblowTimeline;
    }

    /// <summary>
    /// 인살 대상으로 선점
    /// </summary>
    public bool SelectExecuted()
    {
        if (!CanBeDeathblowTarget)
            return false;

        AIController.ResetCombatContext();
        StateMachine.TransitionTo(StateMachine.EnemyExecuteState);
        return IsBeingExecuted;
    }
}
