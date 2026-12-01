public abstract class EnemyState : State
{
    protected readonly Enemy enemy;
    protected readonly EnemyStateMachine stateMachine;

    public EnemyState(Enemy enemy, EnemyStateMachine stateMachine)
    {
        this.enemy = enemy;
        this.stateMachine = stateMachine;
    }

    /// <summary>
    /// Hit 으로 끊길 수 있는 상태인가
    /// </summary>
    public virtual bool CanEnterHitState => true;

    /// <summary>
    /// 피격시 상태 처리
    /// </summary>
    public virtual void OnHit(in DamageResult result)
    {
        if (!CanEnterHitState)
            return;

        stateMachine.EnemyHitState.EnterOrRestart(result);
    }

    protected void StopActionMotion()
    {
        enemy.Motor.Stop();
        enemy.Motor.StopKnockback();
    }
}
