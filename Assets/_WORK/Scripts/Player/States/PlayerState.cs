using UnityEngine;

public abstract class PlayerState : State
{
    protected Player player;
    protected PlayerStateMachine stateMachine;

    public PlayerState(Player player, PlayerStateMachine stateMachine)
    {
        this.player = player;
        this.stateMachine = stateMachine;
    }

    /// <summary>Heavy의 직접 피격은 다운, 나머지는 일반 피격으로 처리합니다.</summary>
    public virtual void ReactToDamage(DamageResult result)
    {
        if (result.DefenseType == DefenseType.None && result.Request.KnockBackLevel == KnockBackLevel.Heavy)
        {
            stateMachine.PlayerKnockdownState.EnterOrRestart();
            return;
        }

        stateMachine.PlayerHitState.EnterOrRestart(result);
    }

    protected void HandleInput(ActionCommand cmd)
    {
        if (cmd == ActionCommand.None)
            return;
        // 지면 판정이 잠깐 끊겨도 점프 입력을 소비하지 않고, 버퍼 유효 시간 동안 다시 확인한다.
        if (cmd == ActionCommand.Jump && !player.Motor.IsGrounded)
            return;
        if (cmd == ActionCommand.Attack && (RequestDeathblow() || !player.Combat.CanStartAttack))
            return;
        player.InputBuffer.Clear();
        switch (cmd)
        {
            case ActionCommand.Attack:
                OnAttackCommand();
                break;
            case ActionCommand.Dodge:
                stateMachine.TransitionTo(stateMachine.PlayerDodgeState);
                break;
            case ActionCommand.Jump:
                stateMachine.TransitionTo(stateMachine.PlayerJumpState);
                break;
        }
    }

    protected virtual void OnAttackCommand()
    {
    }

    protected void StopActionMotion(bool stopKnockback = true)
    {
        player.Motor.SetMovement(Vector3.zero);
        if (stopKnockback)
            player.Motor.StopKnockback();
        player.Combat.EndAttack();
    }

    /// <summary>
    /// 특정 state에서 움직임을 구현해야할 때 사용할 함수, 애니메이션도 같이 됨.
    /// </summary>
    protected void UpdateLocomotionAnimation(Vector3 moveDir, bool isSprinting = false)
    {
        if (moveDir.sqrMagnitude < 0.0001f)
        {
            player.AnimatorController.UpdateLocomotion(0f, 0f);
            return;
        }

        if (isSprinting)
        {
            player.AnimatorController.UpdateLocomotion(0f, player.InputHandler.MoveAmount, true);
            return;
        }

        Vector2 input = GetLocomotionInput(moveDir);
        player.AnimatorController.UpdateLocomotion(input.x, input.y);
    }

    protected Vector2 GetLocomotionInput(Vector3 moveDir)
    {
        if (player.IsLockOn)
        {
            Vector3 localMove = player.transform.InverseTransformDirection(moveDir);
            return new Vector2(localMove.x, localMove.z);
        }

        return new Vector2(0f, player.InputHandler.MoveAmount);
    }

    /// <summary>
    /// 특정 state에서 회전을 구현해야 할 때 사용할 함수
    /// </summary>
    protected void RotateToTargetOrMove(Vector3 moveDir)
    {
        Vector3 direction = player.IsLockOn
            ? player.TargetingSystem.CurrentTarget.transform.position - player.transform.position : moveDir;

        player.Motor.RotateToDirection(direction);
    }

    /// <summary>
    /// 인살이 가능한 상태일 때 인살로 전환할 수 있도록
    /// </summary>
    protected bool RequestDeathblow()
    {
        if (player.TargetingSystem == null || !player.TargetingSystem.GetDeathblowPlan(out DeathblowPlan plan))
            return false;

        player.InputBuffer.Clear();
        stateMachine.EnterDeathblow(plan);
        return true;
    }
}
