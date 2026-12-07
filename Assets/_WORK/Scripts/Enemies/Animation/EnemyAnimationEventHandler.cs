using UnityEngine;

/// <summary>Root Motion을 EnemyMotor에 전달</summary>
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

    /// <summary>Root Motion에 대한 이동</summary>
    public void OnAnimatorMove()
    {
        if (enemy == null)
            return;

        EnemyState currentState = enemy.StateMachine?.CurrentState;
        if (currentState == null || !currentState.UseRootMotion)
            return;

        enemy.Motor.HandleRootMotion(anim.deltaPosition, anim.deltaRotation);
        evaluatedAttack = currentState as EnemyAttackState;
    }

    private void LateUpdate()
    {
        EnemyAttackState attack = evaluatedAttack;
        evaluatedAttack = null;
        if (attack != null && enemy.StateMachine.CurrentState == attack)
            attack.UpdateAnimation();
    }
}
