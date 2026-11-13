using UnityEngine;

/// <summary>
/// Root Motion을 EnemyMotor 에 전달
/// </summary>
[RequireComponent(typeof(Animator))]
[DefaultExecutionOrder(-300)]
public class EnemyAnimationEventHandler : MonoBehaviour
{
    private Enemy enemy;
    private Animator anim;
    private EnemyAttackState evaluatedAttack;

    private void Awake()
    {
        enemy = GetComponentInParent<Enemy>();
        anim = GetComponent<Animator>();
    }

    /// <summary>Root Motion에 대한 이동량을 NavMeshAgent에 반영</summary>
    public void OnAnimatorMove()
    {
        if (enemy == null)
            return;

        EnemyState currentState = enemy.StateMachine?.CurrentState;
        if (currentState == null || !currentState.UseRootMotion)
            return;

        Transform attackTarget = currentState is EnemyAttackState
            && Player.Instance != null
            ? Player.Instance.transform
            : null;
        enemy.Motor.ApplyRootMotion(anim.deltaPosition, anim.deltaRotation, attackTarget);
        evaluatedAttack = currentState as EnemyAttackState;
    }

    private void LateUpdate()
    {
        // Animator와 손의 ParentConstraint가 이번 자세를 반영한 뒤 타격하고, 그 결과로 다음 동작을 고릅니다.
        EnemyAttackState attack = evaluatedAttack;
        evaluatedAttack = null;
        if (attack != null && enemy.StateMachine.CurrentState == attack)
            attack.UpdateAnimation();
    }
}
