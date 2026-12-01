using UnityEngine;

using SoundEffectManager;
/// <summary>
/// AI가 선택한 공격 데이터를 소비 후 WindUp -> Active -> Recovery 순으로 실행
/// </summary>
public class EnemyAttackState : EnemyState
{
    private enum AttackContact { NoContact, Contact, Parried }

    private EnemyAttackData nextAttack;
    private AttackContact attackContact;
    private AttackPhase phase;
    private float prevFrame;
    private float reboundEndTime;
    private bool completed;

    private EnemyAttackData Attack => enemy.Combat.CurrentAttack;
    private bool IsRebounding => phase == AttackPhase.Rebound;
    private bool HasHitWindow => Attack != null && Attack.HasHitWindow;
    private bool HasWindUpResistance => Attack.WindUpResistanceStartFrame == 0f
        || (Attack.WindUpResistanceStartFrame > 0f && enemy.AnimationController.GetFrame(Attack.AnimationHash, out float frame) && frame >= Attack.WindUpResistanceStartFrame);

    //============ 외부에서 읽는 공격 상태 ============

    public override bool UseRootMotion => !IsRebounding;
    public bool CanAssistAttackReach => phase is AttackPhase.WindUp or AttackPhase.Active && HasHitWindow;
    public bool CanStartAttackPressure => phase == AttackPhase.Active;
    public bool CanMaintainAttackPressure => !IsRebounding && HasHitWindow;

    public override bool CanEnterHitState => IsRebounding || Attack == null
        || (phase == AttackPhase.Recovery && nextAttack == null)
        || (phase == AttackPhase.WindUp && !enemy.AIController.IsCounterAttack && !HasWindUpResistance);

    public EnemyAttackState(Enemy enemy, EnemyStateMachine stateMachine) : base(enemy, stateMachine) { }

    //============ 공격 진입과 준비 ============

    internal void EnterWith(EnemyAttackData attack)
    {
        nextAttack = attack;
        stateMachine.TransitionTo(this);
    }

    public override void Enter()
    {
        enemy.Motor.Stop();
        completed = false;
        EnemyAttackData attack = nextAttack;

        if (attack == null)
        {
            stateMachine.TransitionTo(stateMachine.EnemyGroundedState);
            return;
        }

        ReadyAttack(attack, true);
    }

    /// <summary>
    /// 공격 준비 완료
    /// </summary>
    private void ReadyAttack(EnemyAttackData attack, bool startsPattern)
    {
        nextAttack = attack.NextComboAttack;
        prevFrame = -1f;
        phase = AttackPhase.WindUp;


        //anim
        float playSpeed = attack.AnimationSpeed * attack.GetPlaySpeed(0f);
        if (!enemy.AnimationController.PlayAttack(attack.AnimationHash, playSpeed))
        {
            stateMachine.TransitionTo(stateMachine.EnemyGroundedState);
            return;
        }

        //실제 공격
        enemy.Combat.SetAttackData(attack);
        ResetAttackContact();
        enemy.AIController.AttackStart(attack, startsPattern);

        if (attack.Type == AttackType.Special && SoundManager.Instance != null)
            SoundManager.Instance.Play(SfxKeys.SpecialAttackWarning, enemy.transform.position);
    }

    //============ 공격 진행과 후속타 ============

    public override void Update()
    {
        if (Attack == null)
            return;

        if (IsRebounding)
        {
            if (IsReboundComplete())
            {
                completed = true;
                stateMachine.TransitionTo(stateMachine.EnemyGroundedState);
            }
            return;
        }

        // 공격 준비 구간에 마지막 목격 위치를 향해 회전
        if (phase == AttackPhase.WindUp)
        {
            EnemyTargetInfo target = enemy.Sense.CurrentTargetInfo;
            if (target.HasTarget)
                enemy.Motor.RotateToTarget(target.TargetPosition);
        }
    }

    /// <summary>
    /// 공격 애니메이션 속 phase별 관리
    /// </summary>
    public void UpdateAnimation()
    {
        if (IsRebounding || Attack == null
            || !enemy.AnimationController.GetProgress(Attack.AnimationHash, out float currentFrame, out float attackProgress))
            return;

        enemy.AnimationController.Animator.speed = Attack.AnimationSpeed * Attack.GetPlaySpeed(attackProgress);

        float lastFrame = prevFrame;
        prevFrame = currentFrame;

        if (phase == AttackPhase.WindUp && currentFrame >= Attack.ActiveStartFrame)
            phase = Attack.HasHitWindow ? AttackPhase.Active : AttackPhase.Recovery;

        if (Attack.HasHitWindow && phase is AttackPhase.WindUp or AttackPhase.Active)
        {
            enemy.Combat.UpdateAttackHits(lastFrame, currentFrame);
            if (IsRebounding || stateMachine.CurrentState != this)
                return;
        }

        if (phase == AttackPhase.Active && currentFrame >= Attack.RecoveryStartFrame)
        {
            phase = AttackPhase.Recovery;
            enemy.Combat.CloseAttackHitWindow(true);
        }

        if (phase == AttackPhase.Recovery && !TryNextCombo(currentFrame) && currentFrame >= Attack.totalFrames)
        {
            completed = true;
            stateMachine.TransitionTo(stateMachine.EnemyGroundedState);
        }
    }

    /// <summary>후속타 시도</summary>
    private bool TryNextCombo(float currentFrame)
    {
        if (nextAttack == null || currentFrame < Mathf.Max(Attack.RecoveryStartFrame, Attack.NextComboStartFrame))
            return false;

        EnemyAttackData comboAttack = nextAttack;
        nextAttack = null;

        if (!CanContinueCombo(comboAttack))
        {
            enemy.Motor.StopAttackPressure();
            return false;
        }

        ReadyAttack(comboAttack, false);
        return true;
    }

    /// <summary>현재 모션의 접촉 조건과 후속타가 닿을 거리를 확인한다.</summary>
    private bool CanContinueCombo(EnemyAttackData comboAttack)
    {
        EnemyTargetInfo target = enemy.Sense.CurrentTargetInfo;
        if (!target.HasTarget || !target.CanSeeTarget)
            return false;

        if (Attack.RequireContactForCombo && attackContact == AttackContact.NoContact)
            return false;

        // 타격창 없는 후속 동작은 거리와 무관하게 이어진다.
        return !comboAttack.HasHitWindow
            || target.Distance <= comboAttack.MaxDistance + CombatSettings.Current.EnemyDistanceTolerance
            || enemy.Motor.CanAssistNextAttack(comboAttack);
    }

    //============ 공격 접촉과 패링 반동 ============

    internal void ResetAttackContact() => attackContact = AttackContact.NoContact;

    /// <summary>공격이 상대에게 닿아 결과가 확정됐을 때</summary>
    public override void AttackAccepted(in DamageResult result)
    {
        // 같은 모션에서 뒤쪽 검이 맞거나 막혀도 앞쪽 검의 패링 기록을 유지한다.
        if (attackContact != AttackContact.Parried)
            attackContact = result.DefenseType == DefenseType.Parry ? AttackContact.Parried : AttackContact.Contact;

        if (Attack != null && result.IsParryRebound)
        {
            BeginRebound(result);
            return;
        }

        if (attackContact == AttackContact.Parried)
            nextAttack = Attack.NextAttackIfParried ?? Attack.NextComboAttack;
        else if (result.DefenseType == DefenseType.NormalGuard && Attack.NextAttackIfBlocked != null)
            nextAttack = Attack.NextAttackIfBlocked;
    }

    /// <summary>
    /// 현재 공격을 중단하고 패링 반동 상태로 전환
    /// </summary>
    private void BeginRebound(in DamageResult result)
    {
        reboundEndTime = Time.time + Mathf.Max(CombatSettings.Current.ParriedRecoveryDuration, Attack.ResponseOpportunityDuration);
        nextAttack = null;
        phase = AttackPhase.Rebound;

        enemy.Combat.CloseAttackHitWindow();
        enemy.Motor.ClearAttackReach();
        enemy.Motor.Stop();

        enemy.AnimationController.PlayAnimation(AnimHash.AttackRebound);
        if (enemy.CanAct)
            enemy.Motor.StartKnockback(-result.HitDirection, KnockBackPolicy.AttackerKnockBack(result));
    }

    /// <summary>
    /// 패링 반동 완료처리
    /// </summary>
    private bool IsReboundComplete()
    {
        if (Time.time < reboundEndTime)
            return false;
        if (enemy.AnimationController.TrackedAnimationHash != AnimHash.AttackRebound)
            return true;

        return enemy.AnimationController.GetProgress(AnimHash.AttackRebound, out float reboundProgress)
            && reboundProgress >= CombatSettings.Current.EnemyReboundExitProgress;
    }

    //============ 공격 종료 ============

    public override void Exit()
    {
        enemy.AnimationController.Animator.speed = 1f;
        ResetAttackContact();
        enemy.AIController.FinishAttack(completed, IsRebounding);
        enemy.Combat.CancelAttack();
        nextAttack = null;
        phase = AttackPhase.WindUp;
    }
}
