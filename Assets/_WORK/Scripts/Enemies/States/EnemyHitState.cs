using UnityEngine;

/// <summary>
/// 피격시 연출과 경직 담당.
/// </summary>
public class EnemyHitState : EnemyState
{
    private float hitRecoveryDuration;

    private DamageResult currentHitData;

    private float stateTimer;
    private int hitReactionCount;
    private int lastHitAttackVersion;

    public EnemyHitState(Enemy enemy, EnemyStateMachine stateMachine) : base(enemy, stateMachine) { }

    /// <summary>피격 정보를 HitState에 전달</summary>
    public void SetHitData(in DamageResult result)
    {
        currentHitData = result;
        lastHitAttackVersion = enemy.AttackObserver.curAttackVersion;
    }

    /// <summary>
    /// Hit 애니메이션 및 경직 시작
    /// </summary>
    private void BeginHitReaction()
    {
        stateTimer = 0f;
        // 적 종류가 아니라 이번에 받은 공격의 강도로 피격 경직을 정합니다.
        hitRecoveryDuration = CombatSettings.Current.GetHitRecoveryTime(currentHitData.Request.KnockBackLevel);
        enemy.Motor.Stop();
        enemy.Combat.CancelAttack();
        enemy.AIController.CancelCounter();

        int animHash = DecideHitReaction(currentHitData);
        if (animHash != 0)
            enemy.AnimationController.PlayReaction(animHash);
    }

    /// <summary>피해 결과에 맞는 피격 애니메이션 선택</summary>
    private int DecideHitReaction(in DamageResult result)
    {
        return AnimationController.GetHitReactionHash(enemy.transform.forward, result);
    }

    /// <summary>
    /// Hit중에 또 Hit당하면
    /// </summary>
    public void RestartHit(in DamageResult result)
    {
        // 체력 피해는 이미 적용됐습니다. 정면의 일반 연타만 경직 시간을 끝없이 갱신하지 않게 합니다.
        if (hitReactionCount >= Mathf.Max(1, enemy.Stats.Data.maximumHitReactions)
            && result.Request.CanGuard && result.Request.KnockBackLevel != KnockBackLevel.Heavy
            && DefenseResolver.IsAttackFromFront(
                enemy.transform.forward,
                result.HitDirection,
                enemy.Stats.Data.guardAngle))
        {
            // 경직을 갱신하지 않아도 이미 맞은 공격으로 기록합니다.
            lastHitAttackVersion = enemy.AttackObserver.curAttackVersion;
            return;
        }

        hitReactionCount++;
        SetHitData(result);
        BeginHitReaction();
    }

    public override void Enter()
    {
        hitReactionCount = 1;
        BeginHitReaction();
    }

    public override void Update()
    {
        stateTimer += Time.deltaTime;

        if (stateTimer >= hitRecoveryDuration)
        {
            // 연타의 타격창 사이에 잠깐 공백이 있어도 피격 복귀는 가드 동작을 먼저 보여줍니다.
            bool shouldRaiseGuard = enemy.Sense.CurrentTargetInfo.HasTarget && enemy.Sense.CanSeeTarget;
            enemy.AIController.FinishHitReaction();
            if (shouldRaiseGuard)
            {
                stateMachine.EnemyGuardState.PrepareHitRecovery(lastHitAttackVersion);
                stateMachine.TransitionTo(stateMachine.EnemyGuardState);
            }
            else
                stateMachine.TransitionTo(stateMachine.EnemyGroundedState);
        }
    }

    public override void Exit()
    {
        stateTimer = 0f;
        hitReactionCount = 0;
    }
}
