using UnityEngine;

/// <summary>추격을 마친 일반 적이 경로를 따라 돌아온 후 스폰 당시 방향으로 대기합니다.</summary>
public class EnemyReturnState : EnemyState
{
    private const float ArrivalDistance = 0.4f;

    public EnemyReturnState(Enemy enemy, EnemyStateMachine stateMachine) : base(enemy, stateMachine) { }

    public override void Enter()
    {
        enemy.AIController.ResetCombatContext();
        enemy.Combat.ClearDefense();
        enemy.Motor.StopKnockback();
        enemy.Motor.ClearAttackReach();
        enemy.Motor.StopAttackPressure();
        enemy.AnimationController.PlayAction(AnimHash.Locomotion);
    }

    public override void Update()
    {
        // 재인지 시 귀환만 취소합니다. 아래의 회복·타겟 초기화는 실행하지 않습니다.
        if (enemy.Sense.IsAlerted)
        {
            stateMachine.TransitionTo(stateMachine.EnemyGroundedState);
            return;
        }

        bool arrived = (enemy.transform.position - enemy.SpawnPosition).sqrMagnitude
            <= ArrivalDistance * ArrivalDistance;

        // 총 귀환 시간은 제한하지 않고, 기존 Motor의 경로 실패·3초 정체 판정만 사용합니다.
        if (!arrived && enemy.Motor.Chase(enemy.SpawnPosition, ArrivalDistance * 0.5f, stallTimeout: 3f))
        {
            Vector2 velocity = enemy.Motor.GetNormalizedVelocity();
            enemy.AnimationController.UpdateLocomotion(velocity.x, velocity.y);
            return;
        }

        // 길이 막혀 돌아갈 수 없을 때만 검증된 생성 위치로 복구합니다.
        if (!arrived)
            enemy.Motor.ResetPosition(enemy.SpawnPosition, enemy.SpawnRotation);
        enemy.transform.rotation = enemy.SpawnRotation;
        enemy.Stats.RestoreHealthAndPosture();
        enemy.ReleasePlayerLevel();
        enemy.Sense.ForgetTarget();
        stateMachine.TransitionTo(stateMachine.EnemyGroundedState);
    }

    public override void Exit()
    {
        enemy.Motor.Stop();
        enemy.AnimationController.ForceStopLocomotion();
    }
}
