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
        // 입력 방향과 무관하게 현재 바라보는 방향을 유지한 채 뒤로 빠집니다.
        // 이 값을 0으로 고정해야 예전에 사용하던 방향 Dodge Blend Tree의 흔적도 남지 않습니다.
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
