using UnityEngine;

/// <summary>
/// 플레이어가 인살 중인 상태
/// </summary>
public class PlayerExecuteState : PlayerState
{
    private Enemy lockOnTargetToRestore;

    public PlayerExecuteState(Player player, PlayerStateMachine stateMachine) : base(player, stateMachine) { }

    //정렬중에 바뀌지 않도록
    public override bool UseRootMotion => !player.Execution.IsAligning;

    public override void Enter()
    {
        if (stateMachine.TakeDeathblowPlan() is not DeathblowPlan plan)
        {
            stateMachine.TransitionTo(stateMachine.PlayerGroundedState);
            return;
        }

        Enemy lockedTarget = player.TargetingSystem.CurrentTarget;
        lockOnTargetToRestore = lockedTarget != null && lockedTarget == plan.Target ? plan.Target : null;

        player.SetInvincible(true);
        player.Combat.EndAttack();
        player.Motor.SetMovement(Vector3.zero);
        player.Motor.StopKnockback();

        player.Execution.OnExecuteEnd += HandleExecutionEnded;

        //기본적인 인살 흐름
        if (player.Execution.StartDeathblow(plan))
        {
            if (stateMachine.CurrentState == this)
                player.TargetingSystem.DeselectTarget();
            return;
        }

        //인살 실패 시
        if (!player.Combat.CanStartAttack)
        {
            stateMachine.TransitionTo(stateMachine.PlayerGroundedState);
            return;
        }

        stateMachine.RequestedAttackData = player.Combat.FirstAttackData;
        stateMachine.TransitionTo(stateMachine.PlayerAttackState);
    }

    /// <summary>
    /// 인살 끝난 후 복귀
    /// </summary>
    private void HandleExecutionEnded()
    {
        if (!player.Execution.isActiveAndEnabled || stateMachine.CurrentState != this)
            return;

        player.TargetingSystem.SelectTarget(lockOnTargetToRestore);
        stateMachine.TransitionTo(stateMachine.PlayerGroundedState);
    }

    public override void Exit()
    {
        player.Execution.OnExecuteEnd -= HandleExecutionEnded;
        lockOnTargetToRestore = null;
        player.SetInvincible(false);
    }
}
