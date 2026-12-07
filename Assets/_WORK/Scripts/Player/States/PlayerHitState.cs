using UnityEngine;

public class PlayerHitState : PlayerState
{
    private float hitRecoveryDuration;
    private float guardDelay;
    private float hitTimer;

    public PlayerHitState(Player player, PlayerStateMachine stateMachine) : base(player, stateMachine) { }

    public override PostureRecoveryMode PostureRecoveryMode => PostureRecoveryMode.HitReaction;

    /// <summary>새 타격의 경직과 피격 모션을 시작합니다. 이미 피격 중이면 상태를 나가지 않고 다시 시작합니다.</summary>
    internal void EnterOrRestart(in DamageResult result)
    {
        if (stateMachine.CurrentState != this)
            stateMachine.TransitionTo(this);

        hitTimer = 0f;
        CombatSettings.ImpactReaction reaction = CombatSettings.Current.GetImpactReaction(result.Request.ImpactLevel);

        hitRecoveryDuration = reaction.HitRecoveryDuration;
        guardDelay = Mathf.Clamp(reaction.HitGuardRecoveryDuration, 0f, hitRecoveryDuration);

        StopActionMotion(false);
        player.AnimatorController.PlayActionInSeconds(AnimationController.GetHitAnimation(player.transform.forward, result.HitDirection, true), track: true);
    }

    public override void Update()
    {
        hitTimer += Time.deltaTime;

        if (hitTimer > hitRecoveryDuration)
        {
            stateMachine.TransitionTo(player.InputHandler.GuardInput ? stateMachine.PlayerGuardState : stateMachine.PlayerGroundedState);
            return;
        }

        if (hitTimer < guardDelay)
            return;

        //버퍼에 있는 가드 소모
        ActionCommand command = player.InputBuffer.Read();
        if (!player.InputHandler.GuardInput && command != ActionCommand.Guard)
            return;
        if (command == ActionCommand.Guard)
            player.InputBuffer.Clear();

        float remainingRecovery = hitRecoveryDuration - hitTimer;
        stateMachine.PlayerGuardState.EnterFromHit(remainingRecovery);
    }
}
