using UnityEngine;

public class PlayerGroundedState : PlayerState
{
    public PlayerGroundedState(Player player, PlayerStateMachine stateMachine) : base(player, stateMachine)
    {
    }

    public override PostureRecoveryMode PostureRecoveryMode => PostureRecoveryMode.Normal;

    private bool IsSprinting => player.InputHandler.SprintInput
        && player.InputHandler.MoveInput != Vector3.zero
        && !player.IsLockOn;

    private bool IsPlayingTransitionMotion =>
        player.AnimatorController.IsPlayingCombatAnim || player.AnimatorController.IsPlayingGuardRelease;

    private bool isKeepingMotion;
    private bool keepGuardReleaseOnEnter;

    internal void KeepGuardReleaseOnEnter() => keepGuardReleaseOnEnter = true;

    public override void Enter()
    {
        isKeepingMotion = keepGuardReleaseOnEnter || IsPlayingTransitionMotion;
        keepGuardReleaseOnEnter = false;
        if (!isKeepingMotion)
            player.AnimatorController.PlayAction(AnimHash.Locomotion);
    }

    public override void Update()
    {
        ActionCommand cmd = player.InputBuffer.Read();
        bool hasGuardCommand = cmd == ActionCommand.Guard;
        if (!hasGuardCommand)
            HandleInput(cmd);
        if (stateMachine.CurrentState != this)
            return;

        if (player.InputHandler.GuardInput || (hasGuardCommand && stateMachine.PlayerGuardState.CanAcceptGuardPress()))
        {
            stateMachine.TransitionTo(stateMachine.PlayerGuardState);
            return;
        } //dodge, jump 동안 선입력된 가드 처리

        Vector3 moveDir = player.GetDesiredMoveDirection();
        if (isKeepingMotion && (moveDir != Vector3.zero || !IsPlayingTransitionMotion))
        {
            isKeepingMotion = false;
            player.AnimatorController.PlayAction(AnimHash.Locomotion);
        }
        float speed = IsSprinting ? player.Motor.SprintSpeed : player.Motor.MoveSpeed;

        player.Motor.SetMoveVelocity(moveDir * speed);

        RotateToTargetOrMove(moveDir);

        UpdateLocomotionAnimation(moveDir, IsSprinting);
    }

    protected override void OnAttackCommand()
    {
        PlayerAttackData attack = IsSprinting && player.Combat.SprintAttackData != null
            ? player.Combat.SprintAttackData : player.Combat.FirstAttackData;

        stateMachine.EnterAttack(attack);
    }
}
