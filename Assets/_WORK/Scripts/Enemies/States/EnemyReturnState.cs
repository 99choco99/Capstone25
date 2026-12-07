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
        enemy.Motor.StopCombatMotion();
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

        if (!arrived && enemy.Motor.Chase(enemy.SpawnPosition, ArrivalDistance * 0.5f))
        {
            Vector2 locomotionInput = enemy.Motor.GetLocomotionInput();
            enemy.AnimationController.UpdateLocomotion(locomotionInput.x, locomotionInput.y);
            return;
        }

        if (!arrived)
            enemy.Motor.ResetToSpawn();
        else
            enemy.transform.rotation = enemy.SpawnRotation;
        enemy.Stats.RestoreHealthAndPosture();
        enemy.Sense.ForgetPlayer();
        stateMachine.TransitionTo(stateMachine.EnemyGroundedState);
    }

    public override void Exit()
    {
        enemy.Motor.Stop();
        enemy.AnimationController.StopLocomotion();
    }
}
