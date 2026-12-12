using System.Collections;
using UnityEngine;

[RequireComponent(typeof(Animator))]
[DefaultExecutionOrder(-300)]
public class PlayerAnimationEventHandler : MonoBehaviour
{
    Player player;
    Animator Anim;
    private PlayerAttackState evaluatedAttack;

    private void Awake()
    {
        player = GetComponentInParent<Player>();
        Anim = GetComponent<Animator>();
    }


    private void OnEnable()
    {
        if (Anim.updateMode == AnimatorUpdateMode.Fixed)
            StartCoroutine(CheckAfterFixedAnimation());
    }

    private void OnDisable()
    {
        StopAllCoroutines();
        evaluatedAttack = null;
    }

    //루트모션 움직임 처리
    private void OnAnimatorMove()
    {
        if (player.StateMachine.CurrentState != null && player.StateMachine.CurrentState.UseRootMotion)
        {
            player.Motor.HandleRootMotion(Anim.deltaPosition, Anim.deltaRotation);

            evaluatedAttack = player.StateMachine.CurrentState as PlayerAttackState;
        }
    }

    // Animator가 자세를 갱신한 뒤 검사하기 위해 LateUpdate
    private void LateUpdate()
    {
        if (Anim.updateMode != AnimatorUpdateMode.Fixed)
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
        PlayerAttackState attack = evaluatedAttack;
        evaluatedAttack = null;
        if (attack != null && player.StateMachine.CurrentState == attack)
            attack.UpdateAttackProgress();
    }
}
