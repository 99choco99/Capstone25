using UnityEngine;

public class PlayerDodgeState : PlayerState
{
    public PlayerDodgeState(Player player, PlayerStateMachine stateMachine) : base(player, stateMachine)
    {
    }

    public override bool UseRootMotion => true;

    private float stateTimer;

    public override void Enter()
    {
        // 입력 방향과 상관없이 바라보는 방향 그대로 뒤로 회피
        player.AnimatorController.StopLocomotion();
        player.Motor.SetMoveVelocity(Vector3.zero);
        player.Motor.StopKnockback();

        stateTimer = 0f;
        player.AnimatorController.PlayAction(AnimHash.Dodge, 0.08f);
        player.Stats.IsInvincible = true;
    }

    public override void Update()
    {
        stateTimer += Time.deltaTime;
        CombatSettings settings = CombatSettings.Current;
        if (stateTimer >= settings.PlayerDodgeInvincibleDuration && player.Stats.IsInvincible)
        {
            player.Stats.IsInvincible = false;
        }

        if (stateTimer >= settings.PlayerDodgeDuration)
        {
            stateMachine.TransitionTo(stateMachine.PlayerGroundedState);
        }
    }

    public override void Exit()
    {
        player.Stats.IsInvincible = false;
        player.Motor.SetMoveVelocity(Vector3.zero);
    }
}
