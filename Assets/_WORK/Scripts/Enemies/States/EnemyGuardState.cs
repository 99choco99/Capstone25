using UnityEngine;

public class EnemyGuardState : EnemyState
{
    private enum GuardMotion { None, Hold, GuardHit }

    private const float GuardHitPoseDuration = 0.2f;
    private float guardHitPoseEndsAt;    // 막기 성공 모션이 Animator에 반영되기 전에 이동·대기 자세로 덮이는 것을 막는다.
    private float? guardHoldEndsAt;      // 피격 후 가드로 복귀하면 이 시각까지 후속타에 대비한다. 그사이라도 못 막으면 다시 피격된다.
    private GuardMotion guardMotion;     // 어떤 가드를 쓸지
    private bool watchForNextAttack;       // 다음 공격을 대비해 guard상태에 머무를지

    public EnemyGuardState(Enemy enemy, EnemyStateMachine stateMachine) : base(enemy, stateMachine) { }
    internal bool IsHoldingGuardPose => Time.time < guardHitPoseEndsAt;
    public override PostureRecoveryMode PostureRecoveryMode => guardHoldEndsAt.HasValue ? PostureRecoveryMode.Disabled : PostureRecoveryMode.Normal;

    //============ 가드 진입 ============

    /// <summary>피격 후 자세 잡고 다시 가드준비</summary>
    public void BeginGuardHoldAfterHit()
    {
        guardHoldEndsAt = Time.time + enemy.Stats.Data.guardHoldDuration;
    }

    public override void Enter()
    {
        watchForNextAttack = guardHoldEndsAt.HasValue;
        enemy.Motor.Stop();

        UpdateGuardPose();
    }

    //============ 방어 예약과 가드 유지 ============

    public override void Update()
    {
        EnemyAttackObserver observer = enemy.AttackObserver;
        EnemyAIController ai = enemy.AIController;
        bool canCheckDefense = !ai.IsWaitingToChooseCounter;
        bool attackInRange = canCheckDefense && observer.IsAttackInRange();

        if (guardHoldEndsAt.HasValue && Time.time >= guardHoldEndsAt.Value)
            guardHoldEndsAt = null;

        bool prepareGuard = false;
        if (attackInRange && ai.Defense.GetDefense(out var decision))
        {
            if (Time.time < decision.ReadyTime || (guardHoldEndsAt.HasValue && decision.Type == DefenseType.None))
            {
                prepareGuard = decision.Type != DefenseType.None;
            }
            else
            {
                ai.Defense.FinishDecision();
                if (decision.Type == DefenseType.None)
                {
                    enemy.Combat.ClearDefense();
                    watchForNextAttack = true;
                    UpdateGuardPose();
                    return;
                }

                // 가드 또는 패링을 등록. 자세 전환은 아래 UpdateGuardPose에서 처리한다.
                enemy.Combat.SetDefense(decision.Type);
            }
        }

        EnemySenseInfo playerInfo = enemy.Sense.PlayerInfo;
        if (playerInfo.HasPlayerPosition)
            enemy.Motor.RotateToTarget(playerInfo.LastPosition);

        bool keepGuardForAttack = attackInRange || (canCheckDefense && watchForNextAttack && observer.HasComboAttackThreat());
        if (canCheckDefense)
            UpdateGuardPose(prepareGuard);

        if (!IsHoldingGuardPose && !guardHoldEndsAt.HasValue && !keepGuardForAttack)
            stateMachine.TransitionTo(stateMachine.EnemyGroundedState);
    }

    /// <summary>가드 자세를 취할지 유지할지 해제할지</summary>
    private void UpdateGuardPose(bool prepareGuard = false)
    {
        if (guardMotion == GuardMotion.GuardHit && (Time.time < guardHitPoseEndsAt || enemy.AnimationController.IsPlayingDefenseAnim))
            return;

        if (enemy.Combat.HasPlannedDefense || prepareGuard)
        {
            if (guardMotion != GuardMotion.Hold)
                PlayGuardPose();
        }
        else if (guardMotion != GuardMotion.None)
        {
            guardMotion = GuardMotion.None;
            enemy.AnimationController.PlayActionInSeconds(AnimHash.Locomotion);
        }
    }
    /// <summary>처음이면 검을 올리고, 방어 직후면 가드 자세로 복귀</summary>
    private void PlayGuardPose()
    {
        int pose = guardMotion == GuardMotion.GuardHit ? AnimHash.GuardHold : AnimHash.Guard;
        if (enemy.AnimationController.PlayActionInSeconds(pose, track: true))
            guardMotion = GuardMotion.Hold;
    }

    //============ 피격 반응과 가드 종료 ============

        /// <summary>가드상태에서 맞았을 때</summary>
    public override void OnHit(in DamageResult result)
    {
        DefenseType defense = result.DefenseType;
        if (defense == DefenseType.None)
        {
            base.OnHit(result);
            return;
        }

        bool isParry = defense == DefenseType.Parry;
        guardMotion = GuardMotion.GuardHit;
        watchForNextAttack = !result.IsParryRebound;

        int animationHash = isParry ? AnimHash.Parry : AnimationController.GetGuardHitAnimation(result);
        bool played = enemy.AnimationController.PlayActionInSeconds(animationHash, track: true);
        float poseDuration = isParry ? CombatSettings.Current.EnemyParryReactionDuration : GuardHitPoseDuration;
        guardHitPoseEndsAt = played ? Time.time + poseDuration : 0f;
        enemy.Combat.ClearDefense();

        if (result.IsParryRebound)
            enemy.AIController.QueueCounter();
    }

    public override void Exit()
    {
        guardHoldEndsAt = null;
        guardMotion = GuardMotion.None;
        enemy.Combat.ClearDefense();
    }
}
