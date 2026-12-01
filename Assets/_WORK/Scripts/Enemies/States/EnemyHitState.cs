using UnityEngine;

/// <summary>
/// 피격시 연출과 경직 담당.
/// </summary>
public class EnemyHitState : EnemyState
{
    private float hitRecoveryDuration;
    private float stateTimer;

    public EnemyHitState(Enemy enemy, EnemyStateMachine stateMachine) : base(enemy, stateMachine) { }

    /// <summary>피격 정보를 HitState에 전달</summary>
    public void EnterOrRestart(in DamageResult result)
    {
        enemy.AIController.Defense.FinishDecision();
        if (stateMachine.CurrentState != this)
            stateMachine.TransitionTo(this);

        stateTimer = 0f;
        hitRecoveryDuration = CombatSettings.Current.GetReaction(result.Request).HitRecoveryDuration;
        enemy.Motor.Stop();
        enemy.Combat.CancelAttack();
        enemy.AnimationController.PlayAnimation(AnimationController.GetHitAnimation(enemy.transform.forward, result));
    }

    public override void Update()
    {
        stateTimer += Time.deltaTime;
        if (stateTimer < hitRecoveryDuration)
            return;

        bool shouldRaiseGuard = enemy.Sense.IsAlerted && enemy.Sense.CanSeeTarget;
        enemy.AIController.FinishHit();
        if (shouldRaiseGuard)
        {
            stateMachine.EnemyGuardState.PrepareGuardAfterHit();
            stateMachine.TransitionTo(stateMachine.EnemyGuardState);
        }
        else
        {
            stateMachine.TransitionTo(stateMachine.EnemyGroundedState);
        }
    }
}
