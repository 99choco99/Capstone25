using UnityEngine;

/// <summary>EnemyAIController가 무엇을 할지 정하고 여기서 어떻게 실행할지 담당</summary>
public class EnemyGroundedState : EnemyState
{
    private EnemyIntentType previousIntentType;
    private bool isKeepingCombatAnim;

    public EnemyGroundedState(Enemy enemy, EnemyStateMachine stateMachine) : base(enemy, stateMachine) { }
    public override PostureRecoveryMode PostureRecoveryMode => PostureRecoveryMode.Normal;

    //==================== 상태 진입과 행동 선택 =====================

    /// <summary>남은 전투 모션이 없으면 이동 모션으로 복귀</summary>
    public override void Enter()
    {
        previousIntentType = EnemyIntentType.HoldPosition;
        enemy.Motor.Stop();

        isKeepingCombatAnim = enemy.AnimationController.IsPlayingCombatAnim;
        if (!isKeepingCombatAnim)
            enemy.AnimationController.PlayAction(AnimHash.Locomotion);
    }

    /// <summary>감지 결과를 AI에 넘기고 선택한 행동을 실행</summary>
    public override void Update()
    {
        EnemySenseInfo playerInfo = enemy.Sense.PlayerInfo;
        bool canMove = !enemy.AnimationController.IsPlayingCombatAnim;
        EnemyIntent intent = enemy.AIController.SelectIntent(playerInfo, canMove);

        EnemyIntentType executedIntentType = intent.Type;
        switch (intent.Type)
        {
            case EnemyIntentType.HoldPosition:
                // 연속 stop 방지
                if (previousIntentType != EnemyIntentType.HoldPosition)
                    enemy.Motor.Stop();
                if (canMove)
                    ResumeLocomotion();
                if (playerInfo.HasPlayerPosition)
                    enemy.Motor.RotateToTarget(playerInfo.LastPosition);
                break;

            case EnemyIntentType.Chase:
                PrepareMovement(intent.Type);
                if (!enemy.Motor.Chase(intent.PlayerPosition, intent.StopDistance, enemy.Sense.CanSeePlayer))
                {
                    enemy.AIController.FailChase();
                    executedIntentType = EnemyIntentType.HoldPosition;
                }
                break;

            case EnemyIntentType.Strafe:
                PrepareMovement(intent.Type);
                enemy.Motor.Strafe(intent.PlayerPosition);
                break;

            case EnemyIntentType.Attack:
            case EnemyIntentType.Counter:
                stateMachine.EnemyAttackState.EnterAttack(intent.AttackData, intent.Type == EnemyIntentType.Counter);
                return;

            case EnemyIntentType.Guard:
                enemy.Combat.SetDefense(intent.Defense);
                stateMachine.TransitionTo(stateMachine.EnemyGuardState);
                return;

            default:
                executedIntentType = previousIntentType;
                break;
        }

        previousIntentType = executedIntentType;
        Vector2 locomotionInput = enemy.Motor.GetLocomotionInput();
        enemy.AnimationController.UpdateLocomotion(locomotionInput.x, locomotionInput.y);
    }

    //============ 이동 준비와 종료 ============

    /// <summary>이동 모션으로 복귀하고 이동 방식이 바뀌면 이전 이동을 정지</summary>
    private void PrepareMovement(EnemyIntentType nextIntent)
    {
        ResumeLocomotion();
        if (previousIntentType != nextIntent)
            enemy.Motor.Stop();
    }

    /// <summary>남겨 둔 전투 모션을 끝내고 이동 모션으로 복귀</summary>
    private void ResumeLocomotion()
    {
        if (!isKeepingCombatAnim)
            return;

        isKeepingCombatAnim = false;
        enemy.AnimationController.PlayAction(AnimHash.Locomotion);
    }

    /// <summary>지상 상태를 벗어날 때 이동과 이동 모션을 정지</summary>
    public override void Exit()
    {
        enemy.Motor.Stop();
        enemy.AnimationController.StopLocomotion();
    }
}
