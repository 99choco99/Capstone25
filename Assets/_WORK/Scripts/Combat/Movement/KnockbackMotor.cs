using UnityEngine;

/// <summary>피격과 반동을 시작하고, 이 캐릭터를 밀고 있는 공격자와의 연결을 관리한다.</summary>
public abstract class KnockbackMotor : MonoBehaviour
{
    //=======================  타격 넉백과 반동 ===================

    protected readonly KnockbackCalculator knockbackCalculator = new();
    protected abstract int TrackedAnimationHash { get; }

    /// <summary>넉백 시작 호출 함수</summary>
    public void StartKnockback(in DamageResult result) => knockbackCalculator.Begin(result.HitDirection, result.DefenderKnockback, TrackedAnimationHash);

    /// <summary>반동으로 인한 넉백 시작</summary>
    public void ReboundKnockBack(in DamageResult result) => knockbackCalculator.Begin(-result.HitDirection, result.AttackerKnockback, TrackedAnimationHash);

    /// <summary>현재 넉백 애니메이션 확인</summary>
    protected void CheckKnockbackAnimation() => knockbackCalculator.UpdateAnimationTracking(TrackedAnimationHash);

    /// <summary>넉백 멈춤</summary>
    public void StopKnockback() => knockbackCalculator.Stop();

    //========== 접촉 후 밀기 (AnimPush) ==========

    protected KnockbackMotor AnimPushTarget { get; private set; }
    private DefenseType animPushDefense;

    /// <summary>AnimPush 준비. 공격자가 접촉 당시의 방어 결과를 기억</summary>
    public void PrepareAnimPush(KnockbackMotor target, in DamageResult result)
    {
        StopAnimPush();
        if (target == null || !KnockbackPolicy.CanApplyAnimPush(result) || !CanStartAnimPush)
            return;

        Vector3 horizontalDistance = target.transform.position - transform.position;
        horizontalDistance.y = 0f;
        if (horizontalDistance.sqrMagnitude < 0.0001f)
            return;

        if (!target.CanReceiveAnimPush(horizontalDistance, result.DefenseType)
            || !target.knockbackCalculator.SetAnimPush(transform, horizontalDistance))
            return;

        AnimPushTarget = target;
        animPushDefense = result.DefenseType;
    }

    /// <summary>수비자를 공격 모션의 전진에 맞춰 민다.</summary>
    protected void AnimPush(Vector3 attackerMovement)
    {
        if (!ValidateAnimPush())
            return;

        KnockbackMotor defender = AnimPushTarget;
        Vector3 displacement = defender.knockbackCalculator.CalculateAnimPush(attackerMovement, defender.transform.position);
        if (displacement.sqrMagnitude > 0f)
            defender.ApplyAnimPush(displacement);
    }

    /// <summary>AnimPush해도 괜찮은지 검증하는 함수</summary>
    protected bool ValidateAnimPush()
    {
        KnockbackMotor target = AnimPushTarget;
        if (target == null)
            return false;

        Vector3 horizontalOffset = target.transform.position - transform.position;
        horizontalOffset.y = 0f;

        //animPush 가능한 상태인지
        if (target.CanReceiveAnimPush(horizontalOffset, animPushDefense))
        {
            target.CheckKnockbackAnimation();   //버전 체크
            if (target.knockbackCalculator.IsAttacker(transform))
                return true;
        }

        StopAnimPush();
        return false;
    }

    public void StopAnimPush()
    {
        if (AnimPushTarget != null)
            AnimPushTarget.knockbackCalculator.ClearPushAttacker(transform);
        AnimPushTarget = null;
    }

    protected abstract bool CanStartAnimPush { get; }
    protected abstract bool CanReceiveAnimPush(Vector3 direction, DefenseType defense);
    internal abstract void ApplyAnimPush(Vector3 displacement);
}
