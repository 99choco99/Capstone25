using UnityEngine;

/// <summary>추격을 마치고 경로를 따라 돌아가는 상태</summary>
public class EnemyReturnState : EnemyState
{
    private const float ArrivalDistance = 0.4f;

    public EnemyReturnState(Enemy enemy, EnemyStateMachine stateMachine) : base(enemy, stateMachine) { }

    public override void Enter()
    {
        enemy.AIController.ResetCombat();
        enemy.Combat.ClearDefense();
        enemy.Motor.StopKnockback();
        enemy.Motor.ClearAttackReach();
        enemy.Motor.StopAttackPressure();
        enemy.AnimationController.PlayAction(AnimHash.Locomotion);
    }

    public override void Update()
    {
        if (enemy.Sense.IsAlerted)
        {
            stateMachine.TransitionTo(stateMachine.EnemyGroundedState);
            return;
        }

        bool arrived = (enemy.transform.position - enemy.SpawnPosition).sqrMagnitude
            <= ArrivalDistance * ArrivalDistance;

        if (!arrived && enemy.Motor.Chase(enemy.SpawnPosition, ArrivalDistance * 0.5f, false, 3f))
        {
            Vector2 velocity = enemy.Motor.GetNormalizedVelocity();
            enemy.AnimationController.UpdateLocomotion(velocity.x, velocity.y);
            return;
        }

        if (!arrived)
            enemy.Motor.ResetPosition(enemy.SpawnPosition, enemy.SpawnRotation);
        else
            enemy.transform.rotation = enemy.SpawnRotation;
        enemy.Stats.RestoreHealthAndPosture();
        enemy.Sense.ForgetTarget();
        stateMachine.TransitionTo(stateMachine.EnemyGroundedState);
    }

    public override void Exit()
    {
        enemy.Motor.Stop();
        enemy.AnimationController.StopLocomotion();
    }
}
