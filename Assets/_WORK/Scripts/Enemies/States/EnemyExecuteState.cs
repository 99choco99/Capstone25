public class EnemyExecuteState : EnemyState
{
    public EnemyExecuteState(Enemy enemy, EnemyStateMachine stateMachine) : base(enemy, stateMachine) { }

    public override bool CanInterrupted => false;
    //정렬중에 움직이지 않기
    public override bool UseRootMotion => !Player.Instance.Execution.IsAligning;

    public override void Enter()
    {
        enemy.Motor.Stop();
        enemy.Motor.StopKnockback();
        enemy.Combat.CancelAttack();
        enemy.Combat.ClearDefense();
        enemy.Stats.IsInvincible = true;
    }

    public override void Exit()
    {
        enemy.Stats.IsInvincible = false;
    }

    /// <summary>
    /// 인살 종료 시 PlayerExecution이 호출
    /// </summary>
    public void ExecutionFinished(bool completed)
    {
        if (completed && enemy.Stats.DeathblowResult())
            return;

        enemy.Sense.Alert(Player.Instance.transform.position);

        if (enemy.Stats.IsHealthDepleted || enemy.Stats.IsPostureBroken)
            stateMachine.TransitionTo(stateMachine.EnemyGroggyState);         //인살 실패시
        else
            stateMachine.TransitionTo(stateMachine.EnemyGroundedState);       //인살 성공시
    }
}
