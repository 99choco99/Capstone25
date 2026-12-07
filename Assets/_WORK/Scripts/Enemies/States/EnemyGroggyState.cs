using UnityEngine;

/// <summary>체력 소진, 체간 붕괴로 인살이 가능한 상태</summary>
public class EnemyGroggyState : EnemyState
{
    private bool isHoldingGroggyPose;
    private bool isRecovering;
    private float stateTimer;

    public EnemyGroggyState(Enemy enemy, EnemyStateMachine stateMachine) : base(enemy, stateMachine) { }

    /// <summary>그로기 중 추가 피격은 경직 State를 덮어쓰지 않음.</summary>
    public override bool CanEnterHitState => false;
    public override bool UseRootMotion => !isHoldingGroggyPose && !isRecovering;

    public override void Enter()
    {
        stateTimer = 0f;
        isHoldingGroggyPose = false;
        isRecovering = false;

        StopActionMotion();
        enemy.AnimationController.PlayActionInSeconds(AnimHash.GroggyEnter, track: true);
    }

    public override void Update()
    {
        stateTimer += Time.deltaTime;
        CombatSettings settings = CombatSettings.Current;
        bool healthDepleted = enemy.Stats.IsHealthDepleted;

        // 일어나는 중에 HP가 0이 되면 회복 모션 대신 인살 대기 자세를 유지한다.
        if ((!isHoldingGroggyPose && stateTimer >= settings.EnemyGroggyEnterDuration) || (isRecovering && healthDepleted))
        {
            isHoldingGroggyPose = true;
            isRecovering = false;
            enemy.AnimationController.PlayAction(AnimHash.Groggy, 0.06f);
        }

        if (healthDepleted)
        {
            // 인살을 시작하면 ExecuteState로 전환되므로 연출 도중에는 유예 만료를 처리하지 않는다.
            if (enemy.Stats.IsDeathDelayOver)
                enemy.Stats.LoseLife();
            return;
        }

        if (!isRecovering && stateTimer >= settings.EnemyPostureBreakRecoveryDelay - settings.EnemyGroggyRecoverDuration)
        {
            isRecovering = true;
            enemy.AnimationController.PlayAction(AnimHash.GroggyRecover, 0.04f);
        }

        if (stateTimer > settings.EnemyPostureBreakRecoveryDelay)
        {
            enemy.Stats.ResetPosture();
            stateMachine.TransitionTo(stateMachine.EnemyGroundedState);
        }
    }
}
