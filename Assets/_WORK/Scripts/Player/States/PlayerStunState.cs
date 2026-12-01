using UnityEngine;

/// <summary>
/// 체간 붕괴 상태
/// </summary>
public class PlayerStunState : PlayerState
{
    public PlayerStunState(Player player, PlayerStateMachine stateMachine) : base(player, stateMachine) { }

    private float stateTimer = 0f;
    private const float StunTransitionDuration = 0.035f;
    private float StunTime => CombatSettings.Current.PlayerPostureBreakDuration;

    public override bool UseRootMotion => true;

    public override void Enter()
    {
        stateTimer = 0f;
        StopActionMotion();
        player.AnimatorController.PlayActionInSeconds(AnimHash.Stun, StunTransitionDuration);
    }

    public override void Update()
    {
        stateTimer += Time.deltaTime;
        if (stateTimer >= StunTime)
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
