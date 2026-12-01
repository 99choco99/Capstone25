using UnityEngine;

public class PlayerDeadState : PlayerState
{
    public PlayerDeadState(Player player, PlayerStateMachine stateMachine) : base(player, stateMachine)
    {
    }

    public override void Enter()
    {
        StopActionMotion();
        player.AnimatorController.PlayAction(AnimHash.Death);
    }
}
