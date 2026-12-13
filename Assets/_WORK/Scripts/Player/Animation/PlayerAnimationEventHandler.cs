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


    private void OnEnable() => StartCoroutine(CheckAfterFixedAnimation());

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

    /// <summary>Animator가 자세를 갱신한 뒤 고정 틱에서 검사</summary>
    private IEnumerator CheckAfterFixedAnimation()
    {
        //FixedUpdate()가 물리 계산을 시키기 전이라면, WaitForFixedUpdate는 물리 계산과 판정이 다 끝난 후
        WaitForFixedUpdate endOfTick = new();
        while (true)
        {
            yield return endOfTick;

            PlayerAttackState attack = evaluatedAttack;
            evaluatedAttack = null;
            if (attack != null && player.StateMachine.CurrentState == attack)
                attack.UpdateAttackProgress();
        }
    }
}
