using UnityEngine;

/// <summary>체간 붕괴 상태</summary>
public class PlayerStunState : PlayerState
{
    public PlayerStunState(Player player, PlayerStateMachine stateMachine) : base(player, stateMachine) { }

    private float stateTimer = 0f;
    private const float StunTransitionDuration = 0.035f;

    private bool hasGuardKnockback;
    public override bool UseRootMotion => !hasGuardKnockback;

    // 강공격 가드 밀림에 붕괴 모션의 뒷걸음이 더해지지 않도록 이동은 Motor만 담당한다.
    public void ApplyGuardKnockback(in DamageResult result)
    {
        hasGuardKnockback = true;
        player.Motor.StartKnockback(result);
    }

    public override void Enter()
    {
        hasGuardKnockback = false;
        stateTimer = 0f;
        StopActionMotion();
        player.AnimatorController.PlayActionInSeconds(AnimHash.Stun, StunTransitionDuration);
    }

    public override void Update()
    {
        stateTimer += Time.deltaTime;
        if (stateTimer >= CombatSettings.Current.PlayerPostureBreakDuration)
        {
            stateMachine.TransitionTo(stateMachine.PlayerGroundedState);
        }
    }

    public override void Exit()
    {
        stateTimer = 0f;
        player.Stats.ResetPosture();
    }
}
