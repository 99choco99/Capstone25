using UnityEngine;

/// <summary>체간 붕괴와 별개인 강공격 그로기. 같은 모션을 쓰며 기존 행동 복귀 대기를 유지합니다.</summary>
public sealed class PlayerKnockdownState : PlayerState
{
    private float phaseTimer;
    private bool isRecovering;
    private bool ownsInvincibility;
    // 기존 기상 클립(0.65초, 빠른 복귀는 1.25배)의 행동 대기를 보존합니다.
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

        // 그로기 중 후속 강공격은 자세를 재시작하지 않고 위험 구간만 연장합니다.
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
        // 그로기 자세를 유지합니다. 누운 자세의 기상 모션은 재생하지 않습니다.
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
