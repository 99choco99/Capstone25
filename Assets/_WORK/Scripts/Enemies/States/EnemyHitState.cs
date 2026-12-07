using UnityEngine;

/// <summary>피격시 연출과 경직 담당.</summary>
public class EnemyHitState : EnemyState
{
    private float hitRecoveryDuration;
    private float stateTimer;

    public EnemyHitState(Enemy enemy, EnemyStateMachine stateMachine) : base(enemy, stateMachine) { }

    /// <summary>피격 정보를 HitState에 전달</summary>
    public void EnterOrRestart(in DamageResult result)
    {
        enemy.AIController.Defense.FinishDecision();
        stateMachine.TransitionTo(this);

        stateTimer = 0f;
        hitRecoveryDuration = CombatSettings.Current.GetImpactReaction(result.Request.ImpactLevel).HitRecoveryDuration;
        enemy.Motor.Stop();
        enemy.AnimationController.PlayActionInSeconds(AnimationController.GetHitAnimation(enemy.transform.forward, result.HitDirection), track: true);
    }

    public override void Update()
    {
        stateTimer += Time.deltaTime;
        if (stateTimer < hitRecoveryDuration)
            return;

        bool shouldRaiseGuard = enemy.Sense.IsAlerted && enemy.Sense.CanSeePlayer;
        enemy.AIController.ResetCombat();
        if (shouldRaiseGuard)
        {
            stateMachine.EnemyGuardState.BeginGuardHoldAfterHit();
            stateMachine.TransitionTo(stateMachine.EnemyGuardState);
        }
        else
        {
            stateMachine.TransitionTo(stateMachine.EnemyGroundedState);
        }
    }
}
