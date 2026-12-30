using UnityEngine;

/// <summary>강공격에 직접 맞았을 때 그로기 상태. 체간 붕괴와 별개</summary>
public sealed class PlayerKnockdownState : PlayerState
{
    private float phaseTimer;
    private bool isRecovering;
    private bool ownsInvincibility;
    // 회복 시작 후 다시 행동할 수 있을 때까지 걸리는 시간
    private float recoveryDuration;

    public PlayerKnockdownState(Player player, PlayerStateMachine stateMachine) : base(player, stateMachine) { }

    public override PostureRecoveryMode PostureRecoveryMode => PostureRecoveryMode.HitReaction;

    internal void EnterOrRestart()
    {
        if (stateMachine.CurrentState != this)
        {
            stateMachine.TransitionTo(this);
            return;
        }

        if (isRecovering)
        {
            ReleaseInvincibility();
            Enter();
            return;
        }

        // 그로기 중 강공격을 또 맞으면 모션은 그대로 두고 회복 대기 시간만 초기화
        phaseTimer = 0f;
    }

    public override void Enter()
    {
        phaseTimer = 0f;
        isRecovering = false;
        ownsInvincibility = false;
        player.InputBuffer.Clear();
        StopActionMotion(false);
        player.AnimatorController.StopLocomotion();
        player.AnimatorController.PlayActionInSeconds(AnimHash.Knockdown, track: true);
    }

    public override void Update()
    {
        player.Motor.SetMoveVelocity(Vector3.zero);
        phaseTimer += Time.deltaTime;
        if (!isRecovering)
        {
            if (!player.AnimatorController.GetProgress(AnimHash.Knockdown, out float knockdownProgress) || knockdownProgress < 1f)
                return;
            float dodgeDelay = Mathf.Max(0f, CombatSettings.Current.PlayerKnockdownDodgeDelay);
            if (phaseTimer >= dodgeDelay && player.InputBuffer.Read() == ActionCommand.Dodge)
            {
                player.InputBuffer.Clear();
                StartRecovery(true);
            }
            else if (phaseTimer >= Mathf.Max(dodgeDelay, CombatSettings.Current.PlayerKnockdownRecoveryDelay))
                StartRecovery(false);
            return;
        }

        if (ownsInvincibility && phaseTimer >= CombatSettings.Current.PlayerDodgeInvincibleDuration)
            ReleaseInvincibility();

        if (phaseTimer >= recoveryDuration)
            stateMachine.TransitionTo(player.InputHandler.GuardInput
                ? stateMachine.PlayerGuardState
                : stateMachine.PlayerGroundedState);
    }

    private void StartRecovery(bool dodge)
    {
        isRecovering = true;
        phaseTimer = 0f;
        CombatSettings settings = CombatSettings.Current;
        recoveryDuration = settings.PlayerKnockdownRecoveryDuration;
        if (dodge)
            recoveryDuration /= settings.PlayerKnockdownEarlyRecoveryMultiplier;
        player.Motor.StopKnockback();
        // 기상 모션 없이 그로기 자세로 복귀 대기
        if (dodge && settings.PlayerDodgeInvincibleDuration > 0f)
        {
            player.Stats.IsInvincible = true;
            ownsInvincibility = true;
        }
    }

    private void ReleaseInvincibility()
    {
        if (!ownsInvincibility)
            return;
        player.Stats.IsInvincible = false;
        ownsInvincibility = false;
    }

    public override void Exit()
    {
        ReleaseInvincibility();
        phaseTimer = 0f;
        isRecovering = false;
    }
}
