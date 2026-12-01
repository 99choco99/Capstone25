using UnityEngine;

public class EnemyGuardState : EnemyState
{
    private enum GuardMotion { None, Hold, GuardHit }

    private float? guardDelayUntil;         // 피격 후 체간 회복과 상태 이탈을 보류하는 구간
    private float minGuardUntil;            // 가드 애니메이션 시간 (최소 가드 유지 시간)
    private GuardMotion guardMotion;
    private bool keepGuardForCombo;

    private bool IsInGuardDelay => guardDelayUntil.HasValue;

    public EnemyGuardState(Enemy enemy, EnemyStateMachine stateMachine) : base(enemy, stateMachine) { }
    public override PostureRecoveryMode PostureRecoveryMode => IsInGuardDelay || (guardMotion == GuardMotion.GuardHit && Time.time < minGuardUntil)
        ? PostureRecoveryMode.Disabled : PostureRecoveryMode.Normal;

    //============ 가드 진입 ============

    /// <summary>피격 후 자세 잡고 다시 가드준비</summary>
    public void PrepareGuardAfterHit()
    {
        float guardDelay = Mathf.Max(AnimationController.GuardTransitionDuration, enemy.Stats.Data.hitGuardRecoveryDuration);
        guardDelayUntil = Time.time + guardDelay;
    }

    public override void Enter()
    {
        keepGuardForCombo = IsInGuardDelay;
        enemy.Motor.Stop();
        minGuardUntil = Time.time + CombatSettings.Current.EnemyGuardDuration;

        if (IsInGuardDelay)
            enemy.Combat.ClearDefense();

        UpdateGuardPose();
    }

    //============ 방어 예약과 가드 유지 ============

    public override void Update()
    {
        EnemyAttackObserver observer = enemy.AttackObserver;
        EnemyAIController ai = enemy.AIController;
        bool canCheckDefense = !ai.HasPendingCounter;
        bool attackInRange = canCheckDefense && observer.IsAttackInRange();

        if (guardDelayUntil.HasValue && Time.time >= guardDelayUntil.Value)
        {
            guardDelayUntil = null;
            minGuardUntil = Mathf.Max(minGuardUntil, Time.time + CombatSettings.Current.EnemyGuardHoldPadding);
        }

        bool prepareGuard = false;
        if (attackInRange && ai.Defense.GetDefense(out var decision))
        {
            if (Time.time < decision.ReadyTime || (IsInGuardDelay && decision.Type == DefenseType.None))
            {
                prepareGuard = decision.Type != DefenseType.None;
            }
            else
            {
                ai.Defense.FinishDecision();
                if (decision.Type == DefenseType.None)
                {
                    enemy.Combat.ClearDefense();
                    keepGuardForCombo = true;
                    UpdateGuardPose();
                    return;
                }

                SetDefense(decision.Type);
            }
        }

        EnemyTargetInfo targetInfo = enemy.Sense.CurrentTargetInfo;
        if (targetInfo.HasTarget)
            enemy.Motor.RotateToTarget(targetInfo.TargetPosition);

        bool keepGuardForAttack = attackInRange || (canCheckDefense && keepGuardForCombo && observer.HasContinuingAttackThreat());
        UpdateGuardPose(prepareGuard);

        if (!IsInGuardDelay && !keepGuardForAttack && Time.time >= minGuardUntil)
            stateMachine.TransitionTo(stateMachine.EnemyGroundedState);
    }

    private void SetDefense(DefenseType defense)
    {
        enemy.Combat.SetDefense(defense);
        if (!enemy.AnimationController.IsPlayingDefenseAnim)
        {
            if (guardMotion == GuardMotion.GuardHit)
                PlayGuardPose();
            minGuardUntil = Time.time + CombatSettings.Current.EnemyGuardDuration;
        }
    }

    /// <summary>
    /// 가드 자세를 취해야 하는가 말아야 하는가를 최종 결정
    /// </summary>
    private void UpdateGuardPose(bool prepareGuard = false)
    {
        if (guardMotion == GuardMotion.GuardHit && (Time.time < minGuardUntil || enemy.AnimationController.IsPlayingDefenseAnim))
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
    /// <summary>
    /// 방어자세 취하기
    /// </summary>
    private void PlayGuardPose()
    {
        int pose = guardMotion == GuardMotion.GuardHit ? AnimHash.GuardHold : AnimHash.Guard;
        guardMotion = enemy.AnimationController.PlayAnimation(pose, AnimationController.GuardTransitionDuration) ? GuardMotion.Hold : GuardMotion.None;
    }

    //============ 피격 반응과 가드 종료 ============

    /// <summary>가드상태에서 맞았을 때</summary>
    public override void OnHit(in DamageResult result)
    {
        DefenseType defense = result.DefenseType;
        if (defense == DefenseType.None)
        {
            if (IsInGuardDelay && CanKeepGuardDelay(result))
            {
                enemy.Combat.ClearDefense();
                enemy.AIController.Defense.FinishDecision();
            }
            else
                base.OnHit(result);
            return;
        }

        bool isParry = defense == DefenseType.Parry;
        guardMotion = GuardMotion.GuardHit;
        keepGuardForCombo = !result.IsParryRebound;

        int animationHash = isParry ? AnimHash.Parry : AnimationController.GetGuardHitAnimation(result);
        enemy.AnimationController.PlayAnimation(animationHash, AnimationController.GuardTransitionDuration);
        enemy.Combat.ClearDefense();

        CombatSettings settings = CombatSettings.Current;
        minGuardUntil = Time.time + (isParry ? settings.EnemyParryReactionDuration : settings.EnemyGuardReactionDuration);

        if (result.IsParryRebound)
            enemy.AIController.QueueCounter();
    }

    private bool CanKeepGuardDelay(in DamageResult result) =>
        result.Request.CanGuard && result.Request.KnockBackLevel != KnockBackLevel.Heavy
        && DefenseRules.IsFrontAttack(enemy.transform.forward, result.HitDirection, enemy.Stats.Data.guardAngle);

    public override void Exit()
    {
        guardDelayUntil = null;
        guardMotion = GuardMotion.None;
        enemy.Combat.ClearDefense();
    }
}
