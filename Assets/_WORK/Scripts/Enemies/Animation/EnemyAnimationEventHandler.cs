using System.Collections;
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

    private void OnEnable()
    {
        if (anim.updateMode == AnimatorUpdateMode.Fixed)
            StartCoroutine(CheckAfterFixedAnimation());
    }

    private void OnDisable()
    {
        StopAllCoroutines();
        evaluatedAttack = null;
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
        if (anim.updateMode != AnimatorUpdateMode.Fixed)
            CheckEvaluatedAttack();
    }

    private IEnumerator CheckAfterFixedAnimation()
    {
        WaitForFixedUpdate endOfTick = new WaitForFixedUpdate();
        while (true)
        {
            yield return endOfTick;
            CheckEvaluatedAttack();
        }
    }

    private void CheckEvaluatedAttack()
    {
        EnemyAttackState attack = evaluatedAttack;
        evaluatedAttack = null;
        if (attack != null && enemy.StateMachine.CurrentState == attack)
            attack.UpdateAnimation();
    }
}
